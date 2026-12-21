using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DshGlobalSelection
{
    // Only accept the layout written by GifWriter. An interrupted final block
    // must never make its way into a recovered animation.
    internal static class GifFile
    {
        public static bool IsComplete(string path)
        {
            bool complete;
            using (var stream = File.OpenRead(path)) Scan(stream, out complete);
            return complete;
        }

        internal static long Scan(Stream input, out bool complete)
        {
            complete = false;
            long last = 0;
            using (var r = new BinaryReader(input, Encoding.ASCII, true))
            {
                try
                {
                    if (Encoding.ASCII.GetString(r.ReadBytes(6)) != "GIF89a") return 0;
                    int width = r.ReadUInt16(), height = r.ReadUInt16();
                    if (width < 1 || height < 1 || width > 1280 || height > 1280 ||
                        r.ReadUInt32() != 0x21000070 || r.ReadUInt16() != 0x0bff ||
                        Encoding.ASCII.GetString(r.ReadBytes(11)) != "NETSCAPE2.0" ||
                        r.ReadUInt32() != 0x0103 || r.ReadByte() != 0) return 0;
                    var scratch = new byte[768];
                    while (true)
                    {
                        byte next = r.ReadByte();
                        if (next == 0x3b)
                        {
                            complete = last != 0 && input.Position == input.Length;
                            return last;
                        }
                        if (next != 0x21 || r.ReadByte() != 0xf9 || r.ReadUInt16() != 0x0404 ||
                            r.ReadUInt16() == 0 || r.ReadUInt16() != 0 || r.ReadByte() != 0x2c) return last;
                        int x = r.ReadUInt16(), y = r.ReadUInt16(), w = r.ReadUInt16(), h = r.ReadUInt16();
                        if (w == 0 || h == 0 || x + w > width || y + h > height ||
                            (last == 0 && (w != width || h != height)) || r.ReadByte() != 0x87 ||
                            r.Read(scratch, 0, 768) != 768 || r.ReadByte() != 8) return last;
                        int n = r.ReadByte();
                        if (n == 0) return last;
                        do
                        {
                            if (r.Read(scratch, 0, n) != n) return last;
                            n = r.ReadByte();
                        } while (n != 0);
                        last = input.Position;
                    }
                }
                catch (EndOfStreamException) { return last; }
            }
        }
    }

    internal sealed class RecordingRecovery
    {
        public readonly string Path;
        public readonly DateTime Modified;
        private readonly long _size;
        private RecordingRecovery(FileInfo file)
        {
            Path = file.FullName;
            Modified = file.LastWriteTimeUtc;
            _size = file.Length;
        }

        private static bool Candidate(FileInfo file)
        {
            Guid id;
            string name = file.Name;
            return name.Length == 46 && name.StartsWith(".dsh-", StringComparison.Ordinal) &&
                Guid.TryParseExact(name.Substring(5, 32), "N", out id) &&
                (name.EndsWith(".part.gif", StringComparison.Ordinal) || name.EndsWith(".part.mp4", StringComparison.Ordinal)) &&
                (file.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0;
        }

        public static List<RecordingRecovery> Find(string folder)
        {
            var list = new List<RecordingRecovery>();
            if (!Directory.Exists(folder)) return list;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles(".dsh-*.part.*"))
            {
                try
                {
                    if (!Candidate(file)) continue;
                    using (File.Open(file.FullName, FileMode.Open, FileAccess.Read, FileShare.None))
                        list.Add(new RecordingRecovery(file));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            list.Sort(delegate(RecordingRecovery a, RecordingRecovery b) { return b.Modified.CompareTo(a.Modified); });
            return list;
        }

        private void Check()
        {
            var file = new FileInfo(Path);
            if (!Candidate(file) || file.Length != _size || file.LastWriteTimeUtc != Modified)
                throw new IOException("File changed");
            using (File.Open(Path, FileMode.Open, FileAccess.Read, FileShare.None)) { }
        }

        public void Delete()
        {
            Check();
            File.Delete(Path);
        }

        public string Recover()
        {
            Check();
            if (RecordingFiles.IsFinalized(Path)) return RecordingFiles.PublishFile(Path, Modified.ToLocalTime());
            if (!Path.EndsWith(".gif", StringComparison.Ordinal)) return null;
            using (var input = File.OpenRead(Path))
            {
                bool complete;
                long count = GifFile.Scan(input, out complete);
                if (count == 0) return null;
                var copy = new RecordingFiles(System.IO.Path.GetDirectoryName(Path), true);
                try
                {
                    input.Position = 0;
                    using (var output = File.OpenWrite(copy.Temporary))
                    {
                        byte[] buffer = new byte[65536];
                        while (count > 0)
                        {
                            int n = input.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
                            if (n == 0) throw new EndOfStreamException();
                            output.Write(buffer, 0, n);
                            count -= n;
                        }
                        output.WriteByte(0x3b);
                    }
                    copy.Publish(Modified.ToLocalTime());
                }
                catch { copy.DiscardEmptyRecording(); throw; }
                return copy.Published;
            }
        }
    }
}
