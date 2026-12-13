using System;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// Which files a glTF model may ask for (#1074). A model names its buffers and images by
    /// URI, and the model comes from a package or from someone else. It may name only files
    /// under one root: the package, or the asset's own folder in the editor. Another scheme
    /// (https, ftp), another host (a network share), an absolute path, a backslash, a drive
    /// or stream name, or a <c>..</c> that climbs out of the root is refused.
    /// </summary>
    public static class GltfUriPolicy
    {
        /// <summary>
        /// Whether <paramref name="request"/> is a file under <paramref name="root"/>; the path
        /// from the root (with '/' between names) comes back in <paramref name="relative"/>.
        /// </summary>
        public static bool TryInside(Uri request, Uri root, out string relative)
        {
            relative = null;
            if (request == null || root == null || !request.IsAbsoluteUri || !root.IsAbsoluteUri)
            {
                return false;
            }

            if (!string.Equals(request.Scheme, root.Scheme, StringComparison.OrdinalIgnoreCase) ||
                request.UserInfo.Length > 0 ||
                !string.Equals(request.Authority, root.Authority, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string rootPath = Uri.UnescapeDataString(root.AbsolutePath);
            if (!rootPath.EndsWith("/", StringComparison.Ordinal))
            {
                rootPath += "/";
            }

            string path = Uri.UnescapeDataString(request.AbsolutePath);
            StringComparison compare = root.IsFile ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!path.StartsWith(rootPath, compare))
            {
                return false;
            }

            string rest = path.Substring(rootPath.Length);
            if (rest.Length == 0 || rest.IndexOfAny(new[] { '\\', ':', '\0' }) >= 0)
            {
                return false;
            }

            foreach (string part in rest.Split('/'))
            {
                if (part.Length == 0 || part == "." || part == "..")
                {
                    return false;
                }
            }

            relative = rest;
            return true;
        }
    }
}
