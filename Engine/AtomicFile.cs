using System;
using System.IO;
using System.Threading;

internal static class AtomicFile
{
    internal static void Replace(string source, string destination, string backup)
    {
        for (int retry = 0; ; retry++)
        {
            try { File.Replace(source, destination, backup); return; }
            catch (IOException error)
            {
                // A short-lived reader can hold the old file without delete sharing.
                if (error.HResult != unchecked((int)0x80070020) || retry == 4) throw;
                Thread.Sleep(10 << retry);
            }
        }
    }
}
