using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Unslop.UnityBridge.Editor.Api
{
    /// <summary>
    /// Follows Bridge API cursor pages until exhausted.
    /// Does not return a partial aggregate when a later page fails or a cursor repeats.
    /// </summary>
    public static class CursorPagination
    {
        /// <summary>Server-enforced maximum page size for Bridge list endpoints.</summary>
        public const int MaxPageLimit = 100;

        /// <summary>Safety cap against runaway pagination (including repeated cursors).</summary>
        public const int MaxPages = 1000;

        /// <summary>
        /// Fetches every page via <paramref name="fetchPage"/> and returns the combined items.
        /// Uses <see cref="MaxPageLimit"/> when <paramref name="pageLimit"/> is null.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when <c>next_cursor</c> repeats or the page budget is exceeded.
        /// Page fetch failures propagate from <paramref name="fetchPage"/> without returning a partial list.
        /// </exception>
        public static async Task<List<T>> FetchAllAsync<T>(
            Func<string, int?, CancellationToken, Task<CursorPage<T>>> fetchPage,
            int? pageLimit = null,
            CancellationToken cancellationToken = default)
        {
            if (fetchPage == null)
            {
                throw new ArgumentNullException(nameof(fetchPage));
            }

            var limit = pageLimit ?? MaxPageLimit;
            if (limit < 1 || limit > MaxPageLimit)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(pageLimit),
                    limit,
                    $"Page limit must be between 1 and {MaxPageLimit}.");
            }

            var results = new List<T>();
            string cursor = null;
            var seenCursors = new HashSet<string>(StringComparer.Ordinal);
            var pageCount = 0;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                pageCount++;
                if (pageCount > MaxPages)
                {
                    throw new InvalidOperationException(
                        $"Cursor pagination exceeded {MaxPages} pages without completing.");
                }

                // Await each page before committing UI-facing aggregates: on failure nothing is returned.
                var page = await fetchPage(cursor, limit, cancellationToken).ConfigureAwait(false);
                if (page?.data != null && page.data.Count > 0)
                {
                    results.AddRange(page.data);
                }

                var next = page?.next_cursor;
                if (string.IsNullOrWhiteSpace(next))
                {
                    return results;
                }

                next = next.Trim();
                if (!seenCursors.Add(next))
                {
                    throw new InvalidOperationException(
                        "Cursor pagination repeated a next_cursor value; refusing to loop forever.");
                }

                if (string.Equals(next, cursor, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "Cursor pagination returned the same cursor without advancing.");
                }

                cursor = next;
            }
        }
    }
}
