using System;
using System.Globalization;
using Unslop.UnityBridge.Editor.Api;

namespace Unslop.UnityBridge.Editor.UI
{
    /// <summary>
    /// Formats asset version rows for the Bridge catalogue UI.
    /// Prefers server-provided mesh tier labels; never invents a tier when the API omitted one.
    /// </summary>
    public static class AssetVersionDisplay
    {
        /// <summary>
        /// Resolves a readable type label for a version.
        /// Order: <c>mesh_tier_label</c>, known <c>mesh_tier</c> mapping, then pipeline_origin fallback.
        /// </summary>
        public static string ResolveTypeLabel(AssetVersionSummaryDto version)
        {
            if (version == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(version.mesh_tier_label))
            {
                return version.mesh_tier_label.Trim();
            }

            if (!string.IsNullOrWhiteSpace(version.mesh_tier))
            {
                return LabelForMeshTier(version.mesh_tier.Trim());
            }

            return FormatPipelineOriginFallback(version.pipeline_origin);
        }

        public static bool IsRecommended(AssetVersionSummaryDto version, string recommendedVersionId)
        {
            return version != null
                   && !string.IsNullOrEmpty(recommendedVersionId)
                   && !string.IsNullOrEmpty(version.asset_version_id)
                   && string.Equals(version.asset_version_id, recommendedVersionId, StringComparison.Ordinal);
        }

        public static string FormatListItem(AssetVersionSummaryDto version, string recommendedVersionId = null)
        {
            if (version == null)
            {
                return string.Empty;
            }

            var type = ResolveTypeLabel(version);
            var typePart = string.IsNullOrEmpty(type) ? string.Empty : $" {type}";
            var recommendedPart = IsRecommended(version, recommendedVersionId) ? " recommended" : string.Empty;
            return $"v{version.version_number}{typePart} {version.state}{recommendedPart}";
        }

        /// <summary>
        /// Full version identity for tooltips (includes UUID). Visible list text stays short via <see cref="FormatListItem"/>.
        /// </summary>
        public static string FormatListTooltip(AssetVersionSummaryDto version, string recommendedVersionId = null)
        {
            if (version == null)
            {
                return string.Empty;
            }

            var header = FormatDetailHeader(version, recommendedVersionId);
            return string.IsNullOrEmpty(version.asset_version_id)
                ? header
                : $"{header}\n{version.asset_version_id}";
        }

        public static string FormatDetailHeader(AssetVersionSummaryDto version, string recommendedVersionId = null)
        {
            if (version == null)
            {
                return string.Empty;
            }

            var type = ResolveTypeLabel(version);
            var typePart = string.IsNullOrEmpty(type) ? string.Empty : $" {type}";
            var recommendedPart = IsRecommended(version, recommendedVersionId) ? " (recommended)" : string.Empty;
            return $"v{version.version_number}{typePart} {version.state}{recommendedPart}";
        }

        static string LabelForMeshTier(string meshTier)
        {
            switch (meshTier)
            {
                case "high_poly":
                    return "High-poly";
                case "game_ready":
                    return "Game-ready";
                default:
                    // Server sent a tier we do not recognise; surface it without inventing High-poly/Game-ready.
                    return HumanizeSnakeCase(meshTier);
            }
        }

        /// <summary>
        /// Readable pipeline origin when no mesh tier is present (e.g. source placeholders).
        /// Does not claim High-poly or Game-ready.
        /// </summary>
        public static string FormatPipelineOriginFallback(string pipelineOrigin)
        {
            if (string.IsNullOrWhiteSpace(pipelineOrigin))
            {
                return null;
            }

            switch (pipelineOrigin.Trim())
            {
                case "meshy_source":
                    return "Meshy source";
                case "buyer_upload":
                    return "Buyer upload";
                case "blender_pipeline":
                    return "Blender pipeline";
                case "artist_delivery":
                    return "Artist delivery";
                default:
                    return HumanizeSnakeCase(pipelineOrigin.Trim());
            }
        }

        static string HumanizeSnakeCase(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var parts = value.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                if (part.Length == 0)
                {
                    continue;
                }

                parts[i] = char.ToUpper(part[0], CultureInfo.InvariantCulture)
                           + part.Substring(1).ToLowerInvariant();
            }

            return string.Join(" ", parts);
        }
    }
}
