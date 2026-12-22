using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using LibGit2Sharp;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// The shipped client's https (#1093): libgit2's smart protocol over .NET's
    /// HttpClient instead of libgit2's own connection, so the game reads every
    /// byte and can stop at any one. libgit2 calls no callback of ours while it
    /// reads a server's list of references, and sets no socket time-out, so a
    /// server sending references for ever kept a given-up job's thread, and its
    /// memory, growing. Here each read waits on the operation's stop (its time
    /// limit, or the caller giving up), which closes the connection; the list
    /// of references is capped at <see cref="MaxListingBytes"/>, and all an
    /// operation receives at <see cref="MaxBytes"/>.
    /// Redirects are followed, as libgit2 does, only for the first request (the
    /// list of references), at most <see cref="MaxRedirects"/> times, never from
    /// https to plain http; a login goes only to the origin of the address
    /// libgit2 was given, never to another host a redirect names.
    /// </summary>
    public sealed partial class LibGit2Runner
    {
        /// <summary>Most bytes a server's list of references may hold (#1093): far more than any package repository needs.</summary>
        public long MaxListingBytes = 16L * 1024 * 1024;

        /// <summary>Most redirects followed for the first request of an operation.</summary>
        public const int MaxRedirects = 5;

        /// <summary>The operation running on this thread: libgit2 makes its transports on the thread that called it.</summary>
        [ThreadStatic]
        static Operation t_Current;

        static readonly HttpClient s_Http = CreateHttp();

        static HttpClient CreateHttp()
        {
            // Redirects are followed by HttpStream itself, by its rules; each operation's stop is its time limit.
            var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("git/2.0");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(BuildInfo.UserAgent);
            return client;
        }

        /// <summary>
        /// Whether a login for the repository at <paramref name="address"/> may
        /// be sent with a request to <paramref name="request"/>: only an https
        /// request to the same host and port, never another host a redirect names.
        /// </summary>
        public static bool LoginMayGoTo(Uri address, Uri request) =>
            address != null && request != null && address.IsAbsoluteUri && request.IsAbsoluteUri
            && request.Scheme == Uri.UriSchemeHttps && address.Scheme == Uri.UriSchemeHttps
            && string.Equals(request.Host, address.Host, StringComparison.OrdinalIgnoreCase) && request.Port == address.Port;

        /// <summary>Hands libgit2's http and https to <see cref="HttpTransport"/>; called once, as libgit2 starts.</summary>
        static void RegisterHttp()
        {
            GlobalSettings.RegisterSmartSubtransport<HttpTransport>("https");
            GlobalSettings.RegisterSmartSubtransport<HttpTransport>("http");
        }

        /// <summary>One connection of libgit2's smart protocol to a repository: the list of references, then the pack.</summary>
        sealed class HttpTransport : RpcSmartSubtransport
        {
            const string ListingSuffix = "/info/refs?service=git-upload-pack";

            /// <summary>The operation that made it; null when LibGit2Sharp is used outside one.</summary>
            public readonly Operation Op = t_Current;

            Uri m_Origin;
            string m_Base;
            string m_LastUrl;
            bool m_AskedLogin;

            /// <summary>The login the origin asked for, sent again with every later request to it.</summary>
            public AuthenticationHeaderValue Login { get; private set; }

            protected override SmartSubtransportStream Action(string url, GitSmartSubtransportAction action)
            {
                url = (url ?? m_LastUrl ?? string.Empty).TrimEnd('/');
                m_LastUrl = url;
                if (m_Origin == null)
                {
                    if (!Uri.TryCreate(url, UriKind.Absolute, out Uri origin)) throw new IOException("invalid address: " + GitRedact.Clean(url));
                    m_Origin = origin;
                }

                switch (action)
                {
                    case GitSmartSubtransportAction.UploadPackList:
                        return new HttpStream(this, new Uri(url + ListingSuffix), false);
                    case GitSmartSubtransportAction.UploadPack:
                        return new HttpStream(this, new Uri((m_Base ?? url) + "/git-upload-pack"), true);
                    default:
                        throw new NotSupportedException("the git client shipped with the game does not push");
                }
            }

            /// <summary>Whether <paramref name="uri"/> is on the origin of the address libgit2 was given: the only one a login goes to.</summary>
            public bool IsOrigin(Uri uri) => m_Origin != null && LoginMayGoTo(m_Origin, uri);

            /// <summary>A redirect of the list of references moves the repository: later requests go to its new address.</summary>
            public void Moved(Uri listing)
            {
                string s = listing.AbsoluteUri;
                if (!s.EndsWith(ListingSuffix, StringComparison.Ordinal)) throw new IOException("the server redirected to an address that is not a git repository");
                m_Base = s.Substring(0, s.Length - ListingSuffix.Length);
            }

            /// <summary>
            /// The operation's token, once, for the address libgit2 was given; true when there is one.
            /// Taken from the operation, not through libgit2, which does not ask a login callback for a transport of ours.
            /// </summary>
            public bool AskLogin()
            {
                if (m_AskedLogin) return false;
                m_AskedLogin = true;
                GitCredential login = Op?.LoginFor(m_Origin.OriginalString);
                if (login == null) return false;
                string pair = (login.Username ?? string.Empty) + ":" + (login.Secret ?? string.Empty);
                Login = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(pair)));
                return true;
            }
        }

        /// <summary>One request: the list of references (GET) or one round of the pack negotiation (POST).</summary>
        sealed class HttpStream : SmartSubtransportStream
        {
            readonly HttpTransport m_Transport;
            readonly bool m_Post;
            readonly MemoryStream m_Request = new MemoryStream();
            readonly byte[] m_Buffer = new byte[64 * 1024];
            Uri m_Uri;
            HttpResponseMessage m_Response;
            Stream m_Body;
            CancellationTokenRegistration m_OnStop;
            long m_Read;

            public HttpStream(HttpTransport transport, Uri uri, bool post) : base(transport)
            {
                m_Transport = transport;
                m_Uri = uri;
                m_Post = post;
            }

            Operation Op => m_Transport.Op;

            CancellationToken Stop => Op?.Stopping ?? CancellationToken.None;

            public override int Write(Stream dataStream, long length)
            {
                // What libgit2 asks for (wants and haves): small, sent once the answer is read.
                if (m_Request.Length + length > 16L * 1024 * 1024) throw new IOException("the request to the server is too large");
                dataStream.CopyTo(m_Request);
                return 0;
            }

            public override int Read(Stream dataStream, long length, out long bytesRead)
            {
                bytesRead = 0;
                if (Stop.IsCancellationRequested) throw Stopped();
                try
                {
                    if (m_Body == null) Open();
                    int n = m_Body.ReadAsync(m_Buffer, 0, (int)Math.Min(m_Buffer.Length, length), Stop).GetAwaiter().GetResult();
                    if (Stop.IsCancellationRequested) throw Stopped();
                    m_Read += n;
                    if (!m_Post && m_Read > (Op?.MaxListingBytes ?? long.MaxValue))
                    {
                        throw new IOException(Translations.T("The server listed more references than a package repository may have."));
                    }

                    if (Op != null && !Op.Received(n))
                    {
                        // TRANSLATORS: A text in the http stream. {0} is the max bytes
                        throw new IOException(Translations.T("The repository is larger than {0} MB.", Op.MaxBytes / (1024 * 1024)));
                    }

                    dataStream.Write(m_Buffer, 0, n);
                    bytesRead = n;
                    return 0;
                }
                catch (Exception) when (Stop.IsCancellationRequested)
                {
                    // The connection was closed because the operation was stopped: say so, not how the read broke.
                    // Under Unity's Mono on Windows the closed read can fail as a socket error, not an IOException (#1190).
                    throw Stopped();
                }
                catch (Exception e)
                {
                    // libgit2 does not always pass this message on: the operation keeps it.
                    if (Op != null && Op.ConnectionError == null) Op.ConnectionError = e.GetBaseException().Message;
                    throw;
                }
            }

            Exception Stopped()
            {
                Op?.MarkStopped();
                return new IOException(Translations.T("git took too long and was stopped."));
            }

            /// <summary>Sends the request, following the redirects and the login the rules allow, and opens the answer.</summary>
            void Open()
            {
                for (int hop = 0; ; hop++)
                {
                    var message = new HttpRequestMessage(m_Post ? HttpMethod.Post : HttpMethod.Get, m_Uri);
                    if (m_Post)
                    {
                        message.Content = new ByteArrayContent(m_Request.ToArray());
                        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-git-upload-pack-request");
                        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/x-git-upload-pack-result"));
                    }

                    if (m_Transport.Login != null && m_Transport.IsOrigin(m_Uri)) message.Headers.Authorization = m_Transport.Login;
                    HttpResponseMessage response = s_Http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, Stop).GetAwaiter().GetResult();
                    int status = (int)response.StatusCode;
                    if (status >= 300 && status < 400 && !m_Post && hop < MaxRedirects)
                    {
                        Uri location = response.Headers.Location;
                        response.Dispose();
                        if (location == null || !Uri.TryCreate(m_Uri, location, out Uri next)) throw new IOException("the server sent a redirect without an address");
                        if (next.Scheme != Uri.UriSchemeHttps && next.Scheme != Uri.UriSchemeHttp) throw new IOException("the server redirected to an address that is not http");
                        if (m_Uri.Scheme == Uri.UriSchemeHttps && next.Scheme != Uri.UriSchemeHttps) throw new IOException("the server redirected to an address that is not https");
                        m_Transport.Moved(next);
                        m_Uri = next;
                        continue;
                    }

                    if (status == 401 && m_Transport.Login == null && m_Transport.IsOrigin(m_Uri) && m_Transport.AskLogin())
                    {
                        response.Dispose();
                        continue;
                    }

                    if (status == 401 || status == 403)
                    {
                        response.Dispose();
                        throw new IOException($"Authentication failed: the server answered {status}");
                    }

                    if (status < 200 || status >= 300)
                    {
                        response.Dispose();
                        throw new IOException($"unexpected http status code: {status}");
                    }

                    m_Response = response;
                    m_Body = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();

                    // Not every runtime ends a read waiting on a silent server when its token is cancelled: closing the answer does.
                    m_OnStop = Stop.Register(() => Close(response));
                    return;
                }
            }

            static void Close(HttpResponseMessage response)
            {
                try
                {
                    response.Dispose();
                }
                catch (Exception)
                {
                    // Already closed.
                }
            }

            protected override void Free()
            {
                m_OnStop.Dispose();
                m_Body?.Dispose();
                m_Response?.Dispose();
                m_Request.Dispose();
                base.Free();
            }
        }
    }
}
