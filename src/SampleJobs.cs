// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Sonus {
  internal static class SampleJobs {
    // Serialize work within each queue while allowing indexing and processing independently.
    static readonly SemaphoreSlim Processing = new SemaphoreSlim(1);
    static readonly SemaphoreSlim Indexing = new SemaphoreSlim(1);

    internal static async Task<T> Process<T>(Func<CancellationToken, T> operation, CancellationToken token, bool indexing = false) {
      var limit = indexing ? Indexing : Processing;
      await limit.WaitAsync(token).ConfigureAwait(false);
      try {
        return await Task.Run(() => operation(token), token).ConfigureAwait(false);
      } finally {
        limit.Release();
      }
    }
  }
}
