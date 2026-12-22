using System;
using System.IO;
using System.Threading;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// What one HTTP transfer got back (<see cref="IHttpTransport"/>): the
    /// status, whether the body arrived whole, and the <c>Retry-After</c>
    /// header a busy server sends (issue #1082).
    /// </summary>
    public struct HttpAnswer
    {
        /// <summary>The HTTP status; 0 when no server answered.</summary>
        public int Status;

        /// <summary>Whether the transfer ran to its end.</summary>
        public bool Transferred;

        /// <summary>Why it did not (curl's message), or null.</summary>
        public string Detail;

        /// <summary>The <c>Retry-After</c> header's value, or null.</summary>
        public string RetryAfter;

        /// <summary>True when the body grew past the limit given and the transfer was stopped (issue #1073); no body is left.</summary>
        public bool TooLarge;
    }

    /// <summary>
    /// How the map builder reaches the web: <see cref="SystemHttp"/> in the
    /// game, a scripted one in tests, so the download rules (issue #1082) are
    /// tested without a network and never against the real servers.
    /// </summary>
    public interface IHttpTransport
    {
        /// <summary>
        /// Sends a GET (<paramref name="postData"/> null) or a form POST of
        /// <c>data=postData</c>, writing the answer's body to
        /// <paramref name="bodyPath"/> whatever its status. Throws an
        /// IOException when nothing answers in time, and
        /// OperationCanceledException when cancelled (leaving no body). A body
        /// that grows past <paramref name="maxBytes"/> stops the transfer
        /// (<see cref="HttpAnswer.TooLarge"/>, no body left); a redirect is
        /// followed only to https, at most <see cref="SystemHttp.MaxRedirects"/>
        /// times (issue #1073).
        /// </summary>
        HttpAnswer Send(string url, string postData, string bodyPath, int timeoutSeconds, long maxBytes, CancellationToken cancel);
    }

    /// <summary>
    /// The game's transport: the system's curl when there is one (Windows 10
    /// and later, macOS and Linux ship it), else HttpClient; both work on any
    /// thread (issue #529). Some servers (overpass-api.de among them) only
    /// speak TLS 1.3, which Unity's own TLS stack does not, hence curl first.
    /// Cancelling stops the transfer at once (issue #526). A download is
    /// stopped when its body passes a size limit, and a redirect is followed
    /// only to https and only a few times (issue #1073). Every request
    /// carries <see cref="BuildInfo.UserAgent"/> (issue #1010). Unity-free.
    /// </summary>
    public sealed class SystemHttp : IHttpTransport
    {
        /// <summary>The one the game uses.</summary>
        public static readonly SystemHttp Shared = new SystemHttp();

        static volatile bool s_NoCurl;
        static readonly System.Net.Http.HttpClient s_Http = new System.Net.Http.HttpClient(
            new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };

        readonly bool m_TryCurl;

        /// <param name="tryCurl">False to use HttpClient only (tests of the fallback).</param>
        public SystemHttp(bool tryCurl = true) => m_TryCurl = tryCurl;

        /// <summary>The most redirects one request follows.</summary>
        public const int MaxRedirects = 3;

        static string UserAgent => BuildInfo.UserAgent;

        /// <summary>
        /// Whether a redirect from <paramref name="from"/> to <paramref name="to"/>
        /// may be followed (issue #1073): only to an https address, so a map
        /// server cannot send the game to cleartext, to a file or to another
        /// protocol. (Where the request was made to, the player's own
        /// settings choose, even an http server of their own.)
        /// </summary>
        public static bool RedirectAllowed(Uri from, Uri to) =>
            from != null && to != null && to.IsAbsoluteUri && to.Scheme == Uri.UriSchemeHttps;

        /// <summary>Whether an HTTP status is a redirect this class follows.</summary>
        static bool IsRedirect(int status) => status == 301 || status == 302 || status == 303 || status == 307 || status == 308;

        public HttpAnswer Send(string url, string postData, string bodyPath, int timeoutSeconds, long maxBytes, CancellationToken cancel)
        {
            OfflineMode.ThrowIfOffline(url); // -osoffline (#1239): no connection is opened
            cancel.ThrowIfCancellationRequested();
            if (maxBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));
            if (m_TryCurl)
            {
                HttpAnswer? viaCurl = TryCurl(url, postData, bodyPath, timeoutSeconds, maxBytes, cancel);
                if (viaCurl.HasValue) return viaCurl.Value;
            }

            return WithHttpClient(url, postData, bodyPath, timeoutSeconds, maxBytes, cancel);
        }

        /// <summary>Null when curl is not installed.</summary>
        static HttpAnswer? TryCurl(string url, string postData, string bodyPath, int timeoutSeconds, long maxBytes, CancellationToken cancel)
        {
            if (s_NoCurl) return null;

            string headers = bodyPath + ".headers";
            string query = null;
            var arguments = new System.Text.StringBuilder();
            // Redirects only to https and only a few (issue #1073); curl's own size limit covers answers that state their length.
            arguments.Append($"-sS -L --proto =http,https --proto-redir =https --max-redirs {MaxRedirects} --max-filesize {maxBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)} --max-time {timeoutSeconds} -A \"{UserAgent}\" -w \"%{{http_code}}\" -D \"{headers}\" -o \"{bodyPath}\" ");
            if (postData != null)
            {
                query = Path.GetTempFileName();
                File.WriteAllText(query, postData);
                arguments.Append($"--data-urlencode \"data@{query}\" ");
            }

            arguments.Append($"\"{url}\"");
            var start = new System.Diagnostics.ProcessStartInfo("curl", arguments.ToString())
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            try
            {
                System.Diagnostics.Process started;
                try
                {
                    started = System.Diagnostics.Process.Start(start);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    s_NoCurl = true; // not installed
                    return null;
                }

                using System.Diagnostics.Process process = started;
                // Read both streams in the background, so the wait below can watch the token (issue #526).
                System.Threading.Tasks.Task<string> output = process.StandardOutput.ReadToEndAsync();
                System.Threading.Tasks.Task<string> error = process.StandardError.ReadToEndAsync();
                bool tooLarge = false;
                while (!process.WaitForExit(100))
                {
                    if (!tooLarge && BodyPassed(bodyPath, maxBytes))
                    {
                        // Chunked or unstated length: curl cannot tell, the file's size does.
                        tooLarge = true;
                        try
                        {
                            process.Kill();
                        }
                        catch (InvalidOperationException)
                        {
                        }
                        catch (System.ComponentModel.Win32Exception)
                        {
                        }
                    }

                    if (cancel.IsCancellationRequested)
                    {
                        try
                        {
                            process.Kill();
                            process.WaitForExit(2000);
                        }
                        catch (InvalidOperationException)
                        {
                            // It had just finished.
                        }
                        catch (System.ComponentModel.Win32Exception)
                        {
                        }

                        DeleteQuietly(bodyPath);
                        cancel.ThrowIfCancellationRequested();
                    }
                }

                process.WaitForExit(); // let the stream reads finish
                int.TryParse(output.Result.Trim(), out int status);
                // curl's exit code 63: the answer stated a length above --max-filesize.
                if (tooLarge || process.ExitCode == 63 || BodyPassed(bodyPath, maxBytes))
                {
                    DeleteQuietly(bodyPath);
                    return new HttpAnswer { Status = status, Transferred = false, TooLarge = true, Detail = $"the answer is larger than {maxBytes} bytes" };
                }

                string retryAfter = null;
                if (File.Exists(headers))
                {
                    retryAfter = OverpassStatus.HeaderValue(File.ReadAllText(headers), "Retry-After");
                }

                return new HttpAnswer
                {
                    Status = status,
                    Transferred = process.ExitCode == 0,
                    Detail = error.Result.Trim(),
                    RetryAfter = retryAfter,
                };
            }
            finally
            {
                DeleteQuietly(headers);
                if (query != null) DeleteQuietly(query);
            }
        }

        static bool BodyPassed(string path, long maxBytes)
        {
            try
            {
                return File.Exists(path) && new FileInfo(path).Length > maxBytes;
            }
            catch (IOException)
            {
                return false;
            }
        }

        /// <summary>The fallback without curl: HttpClient, which unlike UnityWebRequest works off the main thread (issue #529).</summary>
        static HttpAnswer WithHttpClient(string url, string postData, string bodyPath, int timeoutSeconds, long maxBytes, CancellationToken cancel)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
            string current = url;
            bool post = postData != null;
            try
            {
                // Redirects are followed by hand, each checked (issue #1073): only to https, at most MaxRedirects.
                for (int hop = 0; ; hop++)
                {
                    using var request = new System.Net.Http.HttpRequestMessage(post ? System.Net.Http.HttpMethod.Post : System.Net.Http.HttpMethod.Get, current);
                    request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                    if (post)
                    {
                        request.Content = new System.Net.Http.StringContent("data=" + Uri.EscapeDataString(postData), System.Text.Encoding.UTF8,
                            "application/x-www-form-urlencoded");
                    }

                    using System.Net.Http.HttpResponseMessage response = s_Http
                        .SendAsync(request, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, limit.Token).GetAwaiter().GetResult();
                    int status = (int)response.StatusCode;
                    if (IsRedirect(status) && response.Headers.Location != null)
                    {
                        Uri from = request.RequestUri;
                        Uri to = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(from, response.Headers.Location);
                        if (hop >= MaxRedirects) throw new IOException($"{url}: more than {MaxRedirects} redirects");
                        if (!RedirectAllowed(from, to)) throw new IOException($"{url}: redirected to {to.Scheme}://{to.Host}, which is not https");
                        current = to.AbsoluteUri;
                        if (status != 307 && status != 308) post = false; // as curl -L does
                        continue;
                    }

                    var answer = new HttpAnswer { Status = status, Transferred = true };
                    if (response.Headers.TryGetValues("Retry-After", out var values))
                    {
                        foreach (string v in values) answer.RetryAfter = v;
                    }

                    long? stated = response.Content.Headers.ContentLength;
                    if (stated.HasValue && stated.Value > maxBytes)
                    {
                        return new HttpAnswer { Status = status, TooLarge = true, Detail = $"the answer is larger than {maxBytes} bytes" };
                    }

                    using Stream body = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                    using (FileStream file = File.Create(bodyPath))
                    {
                        if (!CopyLimited(body, file, maxBytes, limit.Token))
                        {
                            file.Dispose();
                            DeleteQuietly(bodyPath);
                            return new HttpAnswer { Status = status, TooLarge = true, Detail = $"the answer is larger than {maxBytes} bytes" };
                        }
                    }

                    return answer;
                }
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                DeleteQuietly(bodyPath);
                throw new IOException($"{url}: no answer within {timeoutSeconds} s");
            }
            catch (System.Net.Http.HttpRequestException e)
            {
                DeleteQuietly(bodyPath);
                throw new IOException($"{url}: {e.GetBaseException().Message}", e);
            }
            catch (OperationCanceledException)
            {
                DeleteQuietly(bodyPath);
                throw;
            }
            catch (IOException)
            {
                DeleteQuietly(bodyPath);
                throw;
            }
        }

        /// <summary>
        /// Copies a stream, stopping when it passes <paramref name="maxBytes"/>;
        /// false then (issue #1073). Also used by the tests, with a stream
        /// that never ends.
        /// </summary>
        public static bool CopyLimited(Stream from, Stream to, long maxBytes, CancellationToken cancel)
        {
            var buffer = new byte[81920];
            long total = 0;
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                int n = from.Read(buffer, 0, buffer.Length);
                if (n <= 0) return true;
                total += n;
                if (total > maxBytes) return false;
                to.Write(buffer, 0, n);
            }
        }

        /// <summary>Deletes a file if it is there, quietly when it cannot.</summary>
        public static void DeleteQuietly(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
