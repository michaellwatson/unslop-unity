using System;

namespace Unslop.UnityBridge.Editor.Api
{
    /// <summary>
    /// Builds thumbnail request paths against the configured API base URL.
    /// Never follows a server-provided absolute <c>thumbnail_url</c> host.
    /// </summary>
    public static class AssetThumbnailPaths
    {
        /// <summary>
        /// True when the catalogue summary indicates a still exists and a fetch should be attempted.
        /// Missing/null/whitespace <paramref name="thumbnailUrl"/> means do not request.
        /// </summary>
        public static bool ShouldRequest(string thumbnailUrl)
            => !string.IsNullOrWhiteSpace(thumbnailUrl);

        /// <summary>
        /// Relative path appended to the client API base (e.g. <c>/assets/{id}/thumbnail</c>).
        /// </summary>
        public static string BuildRelativePath(string assetId)
        {
            if (string.IsNullOrWhiteSpace(assetId))
            {
                throw new ArgumentException("assetId is required.", nameof(assetId));
            }

            return "/assets/" + Uri.EscapeDataString(assetId.Trim()) + "/thumbnail";
        }

        /// <summary>
        /// Absolute request URL using the configured API base, ignoring any host in <paramref name="thumbnailUrl"/>.
        /// Returns null when a request should not be made.
        /// </summary>
        public static string BuildRequestUrl(string apiBaseUrl, string assetId, string thumbnailUrl)
        {
            if (!ShouldRequest(thumbnailUrl) || string.IsNullOrWhiteSpace(assetId))
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(apiBaseUrl))
            {
                throw new ArgumentException("API base URL is required.", nameof(apiBaseUrl));
            }

            return apiBaseUrl.TrimEnd('/') + BuildRelativePath(assetId);
        }
    }
}
