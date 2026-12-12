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
        /// OperationCanceledException when cancelled (leaving no body).
        /// </summary>
        HttpAnswer Send(string url, string postData, string bodyPath, int timeoutSeconds, CancellationToken cancel);
    }

    /// <summary>
    /// The game's transport: the system's curl when there is one (Windows 10
    /// and later, macOS and Linux ship it), else HttpClient; both work on any
    /// thread (issue #529). Some servers (overpass-api.de among them) only
    /// speak TLS 1.3, which Unity's own TLS stack does not, hence curl first.
    /// Cancelling stops the transfer at once (issue #526). Every request
    /// carries <see cref="BuildInfo.UserAgent"/> (issue #1010). Unity-free.
    /// </summary>
    public sealed class SystemHttp : IHttpTransport
    {
        /// <summary>The one the game uses.</summary>
        public static readonly SystemHttp Shared = new SystemHttp();

        static volatile bool s_NoCurl;
        static readonly System.Net.Http.HttpClient s_Http = new System.Net.Http.HttpClient { Timeout = Timeout.InfiniteTimeSpan };

        readonly bool m_TryCurl;

        /// <param name="tryCurl">False to use HttpClient only (tests of the fallback).</param>
        public SystemHttp(bool tryCurl = true) => m_TryCurl = tryCurl;

        static string UserAgent => BuildInfo.UserAgent;

        public HttpAnswer Send(string url, string postData, string bodyPath, int timeoutSeconds, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if (m_TryCurl)
            {
                HttpAnswer? viaCurl = TryCurl(url, postData, bodyPath, timeoutSeconds, cancel);
                if (viaCurl.HasValue) return viaCurl.Value;
            }

            return WithHttpClient(url, postData, bodyPath, timeoutSeconds, cancel);
        }

        /// <summary>Null when curl is not installed.</summary>
        static HttpAnswer? TryCurl(string url, string postData, string bodyPath, int timeoutSeconds, CancellationToken cancel)
        {
            if (s_NoCurl) return null;

            string headers = bodyPath + ".headers";
            string query = null;
            var arguments = new System.Text.StringBuilder();
            arguments.Append($"-sS -L --max-time {timeoutSeconds} -A \"{UserAgent}\" -w \"%{{http_code}}\" -D \"{headers}\" -o \"{bodyPath}\" ");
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
                while (!process.WaitForExit(100))
                {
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

        /// <summary>The fallback without curl: HttpClient, which unlike UnityWebRequest works off the main thread (issue #529).</summary>
        static HttpAnswer WithHttpClient(string url, string postData, string bodyPath, int timeoutSeconds, CancellationToken cancel)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
            using var request = new System.Net.Http.HttpRequestMessage(postData == null ? System.Net.Http.HttpMethod.Get : System.Net.Http.HttpMethod.Post, url);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            if (postData != null)
            {
                request.Content = new System.Net.Http.StringContent("data=" + Uri.EscapeDataString(postData), System.Text.Encoding.UTF8,
                    "application/x-www-form-urlencoded");
            }

            try
            {
                using System.Net.Http.HttpResponseMessage response = s_Http
                    .SendAsync(request, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, limit.Token).GetAwaiter().GetResult();
                var answer = new HttpAnswer { Status = (int)response.StatusCode, Transferred = true };
                if (response.Headers.TryGetValues("Retry-After", out var values))
                {
                    foreach (string v in values) answer.RetryAfter = v;
                }

                using Stream body = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                using FileStream file = File.Create(bodyPath);
                body.CopyToAsync(file, 81920, limit.Token).GetAwaiter().GetResult();
                return answer;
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
