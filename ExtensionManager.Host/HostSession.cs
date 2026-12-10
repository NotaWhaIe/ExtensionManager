using System;
using System.IO;
using System.Threading;

namespace ExtensionManager.Infrastructure
{
    public static class HostSession
    {
        private static FileStream cacheLease;
        private static int users;
        internal static bool IsBusy => Volatile.Read(ref users) != 0;

        public static string GetCacheDirectory(Func<FileStream> open)
        {
            // Revit commands run on its UI thread. The lease belongs to the Host for the whole session.
            cacheLease ??= open();
            return Path.GetDirectoryName(cacheLease.Name);
        }

        public static IDisposable HoldLogic() => new Lifetime();

        private sealed class Lifetime : IDisposable
        {
            private int held = 1;
            public Lifetime() => Interlocked.Increment(ref users);
            public void Dispose()
            {
                if (Interlocked.Exchange(ref held, 0) != 0)
                    Interlocked.Decrement(ref users);
            }
        }

        internal static void Shutdown()
        {
            cacheLease?.Dispose();
            cacheLease = null;
        }
    }
}
