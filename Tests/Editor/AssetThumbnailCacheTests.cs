using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Unslop.UnityBridge.Editor.Api;
using Unslop.UnityBridge.Editor.UI;
using UnityEngine;

namespace Unslop.UnityBridge.Editor.Tests
{
    public sealed class AssetThumbnailCacheTests
    {
        // 1x1 PNG
        static readonly byte[] TinyPng = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

        [Test]
        public void GetOrRequest_WithoutThumbnailUrl_ReturnsPlaceholderAndDoesNotFetch()
        {
            var api = new FakeApiClient();
            using var cache = new AssetThumbnailCache(() => api, null);

            var tex = cache.GetOrRequest("as_1", null);
            Assert.That(tex, Is.SameAs(cache.Placeholder));
            Assert.That(api.ThumbnailCalls, Is.Empty);
        }

        [Test]
        public async Task GetOrRequest_WithThumbnailUrl_FetchesOnceAndCaches()
        {
            var api = new FakeApiClient { ThumbnailBytes = TinyPng };
            var updates = 0;
            using var cache = new AssetThumbnailCache(() => api, () => updates++);

            var first = cache.GetOrRequest("as_1", "https://misconfigured.example/assets/as_1/thumbnail");
            Assert.That(first, Is.SameAs(cache.Placeholder));

            await WaitUntil(() => api.ThumbnailCalls.Count >= 1 || updates > 0, 2000);
            await WaitUntil(() => updates > 0, 2000);

            var second = cache.GetOrRequest("as_1", "https://misconfigured.example/assets/as_1/thumbnail");
            Assert.That(second, Is.Not.SameAs(cache.Placeholder));
            Assert.That(api.ThumbnailCalls, Is.EqualTo(new[] { "as_1" }));
            Assert.That(updates, Is.EqualTo(1));
        }

        [Test]
        public async Task GetOrRequest_FailedFetch_DoesNotRetry()
        {
            var api = new FakeApiClient { ThumbnailBytes = null };
            using var cache = new AssetThumbnailCache(() => api, null);

            cache.GetOrRequest("as_fail", "https://example.test/thumb");
            await WaitUntil(() => api.ThumbnailCalls.Count >= 1, 2000);

            // Allow the failure path to settle.
            await Task.Yield();
            await Task.Yield();

            cache.GetOrRequest("as_fail", "https://example.test/thumb");
            Assert.That(api.ThumbnailCalls, Is.EqualTo(new[] { "as_fail" }));
        }

        [Test]
        public void DecodeAndDownscale_RejectsEmptyBytes()
        {
            Assert.That(AssetThumbnailCache.DecodeAndDownscale(null, 36), Is.Null);
            Assert.That(AssetThumbnailCache.DecodeAndDownscale(Array.Empty<byte>(), 36), Is.Null);
        }

        [Test]
        public void DecodeAndDownscale_LoadsTinyPng()
        {
            var tex = AssetThumbnailCache.DecodeAndDownscale(TinyPng, 36);
            Assert.That(tex, Is.Not.Null);
            Assert.That(tex.width, Is.EqualTo(1));
            Assert.That(tex.height, Is.EqualTo(1));
            UnityEngine.Object.DestroyImmediate(tex);
        }

        [Test]
        public void MaxConcurrentFetches_IsFour()
        {
            Assert.That(AssetThumbnailCache.MaxConcurrentFetches, Is.EqualTo(4));
        }

        static async Task WaitUntil(Func<bool> condition, int timeoutMs)
        {
            var start = DateTime.UtcNow;
            while (!condition())
            {
                if ((DateTime.UtcNow - start).TotalMilliseconds > timeoutMs)
                {
                    Assert.Fail("Timed out waiting for condition.");
                }

                await Task.Yield();
            }
        }

        sealed class FakeApiClient : IUnslopApiClient
        {
            public byte[] ThumbnailBytes { get; set; }
            public List<string> ThumbnailCalls { get; } = new List<string>();
            public string LastCorrelationId { get; private set; }

            public Task<byte[]> TryDownloadAssetThumbnailAsync(string assetId, CancellationToken cancellationToken = default)
            {
                ThumbnailCalls.Add(assetId);
                LastCorrelationId = "test";
                return Task.FromResult(ThumbnailBytes);
            }

            public Task<CursorPage<ProjectDto>> ListProjectsAsync(string cursor = null, int? limit = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task<ProjectDto> GetProjectAsync(string projectId, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task<CursorPage<AssetSummaryDto>> ListProjectAssetsAsync(string projectId, string cursor = null, int? limit = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task<AssetSummaryDto> GetAssetAsync(string assetId, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task<CursorPage<AssetVersionSummaryDto>> ListAssetVersionsAsync(string assetId, string cursor = null, int? limit = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task<AssetVersionDetailDto> GetAssetVersionAsync(string assetId, string versionId, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task<DownloadGrantDto> CreateDownloadGrantAsync(string assetVersionId, DownloadGrantRequestDto request = null, string idempotencyKey = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task<AssetUpdateCheckResponseDto> AssetUpdateChecksAsync(string projectId, AssetUpdateCheckRequestDto request, string idempotencyKey = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task UpsertInstallReportAsync(string projectId, string assetId, InstallReportDto report, string idempotencyKey = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task PinAssetAsync(string projectId, string assetId, PinRequestDto request, string idempotencyKey = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task UnpinAssetAsync(string projectId, string assetId, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task RecordCandidateDecisionAsync(string projectId, string assetId, CandidateDecisionDto decision, string idempotencyKey = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task<CursorPage<PhysicalSpecRevisionDto>> ListPhysicalSpecRevisionsAsync(string assetId, string cursor = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task<PhysicalSpecRevisionDto> CreatePhysicalSpecRevisionAsync(string assetId, PhysicalSpecCreateDto request, string ifMatch, string idempotencyKey = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task<CursorPage<ScaleConfirmationDto>> ListScaleConfirmationsAsync(string assetId, string engine = "unity", string cursor = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
            public Task<ScaleConfirmationDto> SubmitScaleConfirmationAsync(string assetId, ScaleConfirmationCreateDto request, string idempotencyKey = null, CancellationToken cancellationToken = default)
                => throw new NotImplementedException();
        }
    }
}
