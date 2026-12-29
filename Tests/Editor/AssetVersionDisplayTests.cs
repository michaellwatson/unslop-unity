using Newtonsoft.Json;
using NUnit.Framework;
using Unslop.UnityBridge.Editor.Api;
using Unslop.UnityBridge.Editor.UI;

namespace Unslop.UnityBridge.Editor.Tests
{
    public sealed class AssetVersionDisplayTests
    {
        [Test]
        public void AssetVersionSummaryDto_DeserializesMeshTierFieldsAndOmitsRemainNull()
        {
            var withTier = JsonConvert.DeserializeObject<AssetVersionSummaryDto>(
                "{\"asset_version_id\":\"av_1\",\"version_number\":2,\"state\":\"published\",\"mesh_tier\":\"high_poly\",\"mesh_tier_label\":\"High-poly\",\"pipeline_origin\":\"blender_pipeline\"}");
            Assert.That(withTier.mesh_tier, Is.EqualTo("high_poly"));
            Assert.That(withTier.mesh_tier_label, Is.EqualTo("High-poly"));

            var legacy = JsonConvert.DeserializeObject<AssetVersionSummaryDto>(
                "{\"asset_version_id\":\"av_legacy\",\"version_number\":1,\"state\":\"published\",\"pipeline_origin\":\"meshy_source\"}");
            Assert.That(legacy.mesh_tier, Is.Null);
            Assert.That(legacy.mesh_tier_label, Is.Null);
            Assert.That(AssetVersionDisplay.ResolveTypeLabel(legacy), Is.EqualTo("Meshy source"));
        }

        [Test]
        public void ResolveTypeLabel_PrefersMeshTierLabel()
        {
            var version = new AssetVersionSummaryDto
            {
                mesh_tier = "game_ready",
                mesh_tier_label = "Game-ready",
                pipeline_origin = "blender_pipeline"
            };

            Assert.That(AssetVersionDisplay.ResolveTypeLabel(version), Is.EqualTo("Game-ready"));
        }

        [Test]
        public void ResolveTypeLabel_MapsKnownMeshTierWhenLabelOmitted()
        {
            Assert.That(
                AssetVersionDisplay.ResolveTypeLabel(new AssetVersionSummaryDto { mesh_tier = "high_poly" }),
                Is.EqualTo("High-poly"));
            Assert.That(
                AssetVersionDisplay.ResolveTypeLabel(new AssetVersionSummaryDto { mesh_tier = "game_ready" }),
                Is.EqualTo("Game-ready"));
        }

        [Test]
        public void ResolveTypeLabel_FallsBackToPipelineOriginWithoutClaimingTier()
        {
            var version = new AssetVersionSummaryDto
            {
                mesh_tier = null,
                mesh_tier_label = null,
                pipeline_origin = "meshy_source"
            };

            var label = AssetVersionDisplay.ResolveTypeLabel(version);
            Assert.That(label, Is.EqualTo("Meshy source"));
            Assert.That(label, Does.Not.Contain("High-poly"));
            Assert.That(label, Does.Not.Contain("Game-ready"));
        }

        [Test]
        public void ResolveTypeLabel_OmitsTypeWhenServerSendsNeitherTierNorPipeline()
        {
            var version = new AssetVersionSummaryDto
            {
                version_number = 1,
                state = "published",
                asset_version_id = "av_1"
            };

            Assert.That(AssetVersionDisplay.ResolveTypeLabel(version), Is.Null);
            Assert.That(
                AssetVersionDisplay.FormatListItem(version),
                Is.EqualTo("v1 published"));
            Assert.That(
                AssetVersionDisplay.FormatListTooltip(version),
                Is.EqualTo("v1 published\nav_1"));
        }

        [Test]
        public void FormatListItem_MarksRecommendedVersionWithoutUuid()
        {
            var version = new AssetVersionSummaryDto
            {
                version_number = 3,
                state = "published",
                asset_version_id = "av_rec",
                mesh_tier_label = "High-poly"
            };

            Assert.That(
                AssetVersionDisplay.FormatListItem(version, "av_rec"),
                Is.EqualTo("v3 High-poly published recommended"));
            Assert.That(
                AssetVersionDisplay.FormatListItem(version, "av_other"),
                Is.EqualTo("v3 High-poly published"));
            Assert.That(
                AssetVersionDisplay.FormatListTooltip(version, "av_rec"),
                Is.EqualTo("v3 High-poly published (recommended)\nav_rec"));
        }

        [Test]
        public void FormatDetailHeader_IncludesTypeAndRecommendedMarker()
        {
            var version = new AssetVersionSummaryDto
            {
                version_number = 2,
                state = "published",
                asset_version_id = "av_2",
                mesh_tier = "game_ready",
                mesh_tier_label = "Game-ready"
            };

            Assert.That(
                AssetVersionDisplay.FormatDetailHeader(version, "av_2"),
                Is.EqualTo("v2 Game-ready published (recommended)"));
        }

        [Test]
        public void FormatPipelineOriginFallback_UsesReadableKnownOrigins()
        {
            Assert.That(AssetVersionDisplay.FormatPipelineOriginFallback("buyer_upload"), Is.EqualTo("Buyer upload"));
            Assert.That(AssetVersionDisplay.FormatPipelineOriginFallback("artist_delivery"), Is.EqualTo("Artist delivery"));
            Assert.That(AssetVersionDisplay.FormatPipelineOriginFallback(null), Is.Null);
            Assert.That(AssetVersionDisplay.FormatPipelineOriginFallback("  "), Is.Null);
        }
    }
}
