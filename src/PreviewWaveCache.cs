// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Sonus {
  internal sealed class PreviewWaveCache {
    sealed class Entry {
      internal string Path;
      internal long Length, Ticks, Bytes;
      internal Tuple<SourceSample, float[]> Preview;
    }

    readonly LinkedList<Entry> recent = new LinkedList<Entry>();
    readonly long budget;
    long bytes;

    internal PreviewWaveCache(long budget = 48L * 1024 * 1024) {
      this.budget = budget;
    }

    internal Tuple<SourceSample, float[]> Read(string path, CancellationToken token) {
      token.ThrowIfCancellationRequested();
      var info = new FileInfo(path);
      long length = info.Length, ticks = info.LastWriteTimeUtc.Ticks;
      lock (recent) {
        var entry = recent.FirstOrDefault(item => String.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
        if (entry != null) {
          recent.Remove(entry);
          if (entry.Length == length && entry.Ticks == ticks) {
            recent.AddFirst(entry);
            return entry.Preview;
          }
          bytes -= entry.Bytes;
        }
      }

      // Decode outside the cache lock; only cache results from an unchanged file.
      var source = SourceSample.Open(path, token);
      var result = Tuple.Create(source, source.Wave.Peaks(0, 1, token));
      info.Refresh();
      long used = 4L * (source.Wave.Samples.LongLength + result.Item2.LongLength);
      if (used > budget || info.Length != length || info.LastWriteTimeUtc.Ticks != ticks) return result;
      lock (recent) {
        if (recent.Any(item => String.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase))) return result;
        while (bytes + used > budget) {
          bytes -= recent.Last.Value.Bytes;
          recent.RemoveLast();
        }
        recent.AddFirst(new Entry { Path = path, Length = length, Ticks = ticks, Bytes = used, Preview = result });
        bytes += used;
      }
      return result;
    }

    internal void Clear() {
      lock (recent) {
        recent.Clear();
        bytes = 0;
      }
    }
  }
}
