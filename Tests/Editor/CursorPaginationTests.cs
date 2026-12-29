using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Unslop.UnityBridge.Editor.Api;

namespace Unslop.UnityBridge.Editor.Tests
{
    public sealed class CursorPaginationTests
    {
        [Test]
        public async Task FetchAllAsync_SinglePage_ReturnsAllItems()
        {
            var calls = 0;
            var items = await CursorPagination.FetchAllAsync(
                (cursor, limit, _) =>
                {
                    calls++;
                    Assert.That(cursor, Is.Null);
                    Assert.That(limit, Is.EqualTo(CursorPagination.MaxPageLimit));
                    return Task.FromResult(new CursorPage<string>
                    {
                        data = new List<string> { "a", "b" },
                        next_cursor = null
                    });
                });

            Assert.That(calls, Is.EqualTo(1));
            Assert.That(items, Is.EqualTo(new[] { "a", "b" }));
        }

        [Test]
        public async Task FetchAllAsync_FollowsCursorUntilExhausted()
        {
            var calls = 0;
            var items = await CursorPagination.FetchAllAsync(
                (cursor, limit, _) =>
                {
                    calls++;
                    if (cursor == null)
                    {
                        return Task.FromResult(new CursorPage<int>
                        {
                            data = new List<int> { 1, 2 },
                            next_cursor = "page2"
                        });
                    }

                    if (cursor == "page2")
                    {
                        return Task.FromResult(new CursorPage<int>
                        {
                            data = new List<int> { 3 },
                            next_cursor = "page3"
                        });
                    }

                    Assert.That(cursor, Is.EqualTo("page3"));
                    return Task.FromResult(new CursorPage<int>
                    {
                        data = new List<int> { 4, 5 },
                        next_cursor = null
                    });
                },
                pageLimit: 50);

            Assert.That(calls, Is.EqualTo(3));
            Assert.That(items, Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
        }

        [Test]
        public void FetchAllAsync_RepeatedCursor_ThrowsWithoutReturningPartial()
        {
            var ex = Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await CursorPagination.FetchAllAsync(
                    (cursor, limit, _) =>
                    {
                        if (cursor == null)
                        {
                            return Task.FromResult(new CursorPage<string>
                            {
                                data = new List<string> { "first" },
                                next_cursor = "loop"
                            });
                        }

                        return Task.FromResult(new CursorPage<string>
                        {
                            data = new List<string> { "second" },
                            next_cursor = "loop"
                        });
                    }));

            Assert.That(ex.Message, Does.Contain("repeated"));
        }

        [Test]
        public void FetchAllAsync_PageFailure_PropagatesAndDoesNotReturnPartial()
        {
            var ex = Assert.ThrowsAsync<UnslopApiException>(async () =>
                await CursorPagination.FetchAllAsync(
                    (cursor, limit, _) =>
                    {
                        if (cursor == null)
                        {
                            return Task.FromResult(new CursorPage<string>
                            {
                                data = new List<string> { "kept-only-if-success" },
                                next_cursor = "page2"
                            });
                        }

                        return Task.FromException<CursorPage<string>>(
                            new UnslopApiException(500, "boom", "corr", null));
                    }));

            Assert.That(ex.Message, Is.EqualTo("boom"));
        }

        [Test]
        public void FetchAllAsync_RejectsInvalidPageLimit()
        {
            Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
                await CursorPagination.FetchAllAsync(
                    (cursor, limit, _) => Task.FromResult(new CursorPage<string>()),
                    pageLimit: 101));
        }

        [Test]
        public async Task FetchAllAsync_NullPage_TreatedAsComplete()
        {
            var items = await CursorPagination.FetchAllAsync(
                (cursor, limit, _) => Task.FromResult<CursorPage<string>>(null));
            Assert.That(items, Is.Empty);
        }

        [Test]
        public void FetchAllAsync_HonoursCancellation()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Assert.ThrowsAsync<OperationCanceledException>(async () =>
                await CursorPagination.FetchAllAsync(
                    (cursor, limit, ct) =>
                    {
                        ct.ThrowIfCancellationRequested();
                        return Task.FromResult(new CursorPage<string>());
                    },
                    cancellationToken: cts.Token));
        }
    }
}
