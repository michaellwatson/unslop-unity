using Newtonsoft.Json;
using NUnit.Framework;
using Unslop.UnityBridge.Editor.Api;

namespace Unslop.UnityBridge.Editor.Tests
{
    public sealed class AssetThumbnailPathsTests
    {
        [Test]
        public void AssetSummaryDto_DeserializesThumbnailUrlAndOmitsRemainNull()
        {
            var withUrl = JsonConvert.DeserializeObject<AssetSummaryDto>(
                "{\"asset_id\":\"as_1\",\"display_name\":\"Chair\",\"thumbnail_url\":\"https://bad.example/api/v1/assets/as_1/thumbnail\"}");
            Assert.That(withUrl.thumbnail_url, Is.EqualTo("https://bad.example/api/v1/assets/as_1/thumbnail"));

            var nullUrl = JsonConvert.DeserializeObject<AssetSummaryDto>(
                "{\"asset_id\":\"as_2\",\"display_name\":\"Table\",\"thumbnail_url\":null}");
            Assert.That(nullUrl.thumbnail_url, Is.Null);

            var legacy = JsonConvert.DeserializeObject<AssetSummaryDto>(
                "{\"asset_id\":\"as_3\",\"display_name\":\"Legacy\"}");
            Assert.That(legacy.thumbnail_url, Is.Null);
        }

        [Test]
        public void ShouldRequest_OnlyWhenThumbnailUrlNonEmpty()
        {
            Assert.That(AssetThumbnailPaths.ShouldRequest("https://example.test/api/v1/assets/a/thumbnail"), Is.True);
            Assert.That(AssetThumbnailPaths.ShouldRequest(" /path "), Is.True);
            Assert.That(AssetThumbnailPaths.ShouldRequest(null), Is.False);
            Assert.That(AssetThumbnailPaths.ShouldRequest(string.Empty), Is.False);
            Assert.That(AssetThumbnailPaths.ShouldRequest("   "), Is.False);
        }

        [Test]
        public void BuildRelativePath_EscapesAssetId()
        {
            Assert.That(
                AssetThumbnailPaths.BuildRelativePath("as_abc"),
                Is.EqualTo("/assets/as_abc/thumbnail"));
            Assert.That(
                AssetThumbnailPaths.BuildRelativePath("id with space"),
                Is.EqualTo("/assets/id%20with%20space/thumbnail"));
        }

        [Test]
        public void BuildRequestUrl_UsesConfiguredBaseAndIgnoresAbsoluteHost()
        {
            var url = AssetThumbnailPaths.BuildRequestUrl(
                "https://unsloplabs.com/api/v1",
                "as_1",
                "http://localhost:8000/api/v1/assets/as_1/thumbnail");

            Assert.That(url, Is.EqualTo("https://unsloplabs.com/api/v1/assets/as_1/thumbnail"));
        }

        [Test]
        public void BuildRequestUrl_ReturnsNullWhenThumbnailUrlMissing()
        {
            Assert.That(
                AssetThumbnailPaths.BuildRequestUrl("https://unsloplabs.com/api/v1", "as_1", null),
                Is.Null);
            Assert.That(
                AssetThumbnailPaths.BuildRequestUrl("https://unsloplabs.com/api/v1", "as_1", string.Empty),
                Is.Null);
        }

        [Test]
        public void BuildRequestUrl_TrimsTrailingSlashOnBase()
        {
            Assert.That(
                AssetThumbnailPaths.BuildRequestUrl(
                    "https://unsloplabs.com/api/v1/",
                    "as_9",
                    "https://misconfigured.example/thumb.png"),
                Is.EqualTo("https://unsloplabs.com/api/v1/assets/as_9/thumbnail"));
        }
    }
}
