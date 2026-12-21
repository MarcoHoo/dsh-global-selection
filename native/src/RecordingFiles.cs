using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DshGlobalSelection
{
    internal sealed class RecordingFiles
    {
        private readonly string _directory;
        public readonly string Temporary;
        public string Published { get; private set; }

        internal static string EnsureFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) folder = RecordingOptions.DefaultFolder();
            // Path.IsPathRooted also accepts "\relative" and drive-relative "C:foo".
            string root = Path.GetPathRoot(folder);
            if (string.IsNullOrEmpty(root) || root.Length < 3)
                throw new IOException("Recording folder must be an absolute path");
            return Directory.CreateDirectory(folder).FullName;
        }

        public RecordingFiles(string folder, bool gif = false)
        {
            _directory = EnsureFolder(folder);
            if (!HasSpace()) throw new IOException("Insufficient space for recording");
            Temporary = Path.Combine(_directory, ".dsh-" + Guid.NewGuid().ToString("N") + (gif ? ".part.gif" : ".part.mp4"));
            using (File.Open(Temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        }

        public bool HasSpace()
        {
            ulong available, total, free;
            string folder = _directory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return GetDiskFreeSpaceEx(folder, out available, out total, out free)
                && available >= 64UL * 1024 * 1024;
        }

        public void Publish(DateTime started)
        {
            if (!IsFinalized(Temporary)) throw new InvalidDataException("Recording not finalized");
            Published = PublishFile(Temporary, started);
        }

        internal static string PublishFile(string source, DateTime started)
        {
            string directory = Path.GetDirectoryName(source);
            string extension = Path.GetExtension(source);
            string stem = "Recording_" + started.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 0; ; i++)
            {
                string name = stem + (i == 0 ? "" : "_" + i) + extension;
                string path = Path.Combine(directory, name);
                try { File.Move(source, path); return path; }
                catch (IOException) { if (!File.Exists(path) || i >= 999) throw; }
            }
        }

        public void DiscardEmptyRecording()
        {
            try { File.Delete(Temporary); }
            catch (Exception ex) { Log.Warn("recording: cleanup " + ex.GetType().Name); }
        }

        // Check the top-level ISO BMFF boxes after the writer has released the
        // file. A file without a completed movie header is never called saved.
        internal static bool IsFinalized(string path)
        {
            if (path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) return GifFile.IsComplete(path);
            bool header = false, media = false, movie = false;
            using (var file = File.OpenRead(path))
            using (var reader = new BinaryReader(file))
            {
                while (file.Position <= file.Length - 8)
                {
                    long start = file.Position;
                    long size = (uint)System.Net.IPAddress.NetworkToHostOrder(reader.ReadInt32());
                    uint type = reader.ReadUInt32();
                    if (size == 1)
                    {
                        if (file.Length - file.Position < 8) return false;
                        size = System.Net.IPAddress.NetworkToHostOrder(reader.ReadInt64());
                    }
                    else if (size == 0) size = file.Length - start;
                    if (size < file.Position - start || size > file.Length - start) return false;
                    if (size > file.Position - start)
                    {
                        if (type == 0x70797466) header = true; // ftyp
                        if (type == 0x7461646d) media = true;  // mdat
                        if (type == 0x766f6f6d) movie = true;  // moov
                    }
                    file.Position = start + size;
                }
                return header && media && movie && file.Position == file.Length;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetDiskFreeSpaceEx(string directory, out ulong available, out ulong total, out ulong free);
    }
}
