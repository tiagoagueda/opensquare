using System;
using System.IO;
using System.Text;
using System.Threading;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Core.Updates
{
    /// <summary>
    /// When the game asks for the latest release, and what it does with the
    /// answer (issue #869; docs/PRIVACY.md, "The update check"). Only a
    /// release build asks, only when the player has not turned it off, never
    /// in a scripted or batch launch, and at most once a day. "Later" hides
    /// the notice for <see cref="RemindDays"/> days; "Skip this version" hides
    /// it until a newer version than the skipped one is out. Unity-free.
    /// </summary>
    public static class UpdatePolicy
    {
        public const long CheckIntervalSeconds = 24 * 60 * 60;

        public const int RemindDays = 7;

        /// <summary>
        /// Whether to ask now. A clock set back (the last check "in the
        /// future") asks again rather than waiting for that day.
        /// </summary>
        public static bool ShouldCheck(bool enabled, bool releaseBuild, bool scripted, long lastCheckUnix, long nowUnix) =>
            enabled && releaseBuild && !scripted && (lastCheckUnix <= 0 || nowUnix - lastCheckUnix >= CheckIntervalSeconds || lastCheckUnix > nowUnix);

        /// <summary>Whether the menu shows the notice for <paramref name="latest"/>.</summary>
        public static bool ShouldShow(string latest, string current, string skipped, long remindAfterUnix, long nowUnix)
        {
            if (!ReleaseVersion.IsNewer(latest, current)) return false;
            if (ReleaseVersion.Parse(skipped) != null && !ReleaseVersion.IsNewer(latest, skipped)) return false;
            return nowUnix >= remindAfterUnix;
        }

        /// <summary>When "Later" lets the notice show again.</summary>
        public static long RemindAfter(long nowUnix) => nowUnix + RemindDays * 24L * 60 * 60;
    }

    /// <summary>
    /// The request itself (issue #869): one GET to the release server, with
    /// the User-Agent every request carries and nothing else, within
    /// <see cref="TimeoutSeconds"/>; a failure is quiet (null and a reason
    /// for the log). Run off the main thread. Tests use a scripted
    /// <see cref="IHttpTransport"/>, never a real server.
    /// </summary>
    public static class UpdateCheck
    {
        public const int TimeoutSeconds = 8;

        public static ReleaseInfo Fetch(IHttpTransport http, string server, string tempFolder, CancellationToken cancel, out string why)
        {
            string url = ReleaseFiles.CleanServer(server);
            string body = Path.Combine(tempFolder, "release-latest-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                Directory.CreateDirectory(tempFolder);
                HttpAnswer answer = http.Send(url, null, body, TimeoutSeconds, ReleaseInfo.MaxAnswerBytes, cancel);
                if (answer.TooLarge)
                {
                    why = "the answer is too large";
                    return null;
                }

                if (!answer.Transferred || answer.Status != 200 || !File.Exists(body))
                {
                    why = "the server answered " + answer.Status;
                    return null;
                }

                if (new FileInfo(body).Length > ReleaseInfo.MaxAnswerBytes)
                {
                    why = "the answer is too large";
                    return null;
                }

                return ReleaseInfo.Parse(File.ReadAllText(body, Encoding.UTF8), url, out why);
            }
            catch (IOException e)
            {
                why = e.Message;
                return null;
            }
            catch (UnauthorizedAccessException e)
            {
                why = e.Message;
                return null;
            }
            finally
            {
                SystemHttp.DeleteQuietly(body);
            }
        }
    }
}
