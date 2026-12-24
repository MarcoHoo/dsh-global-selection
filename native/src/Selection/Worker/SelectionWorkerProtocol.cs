using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DshScreenKit
{
    // The private pipe keeps the v1.3.6 shape. String paths never drive
    // control flow outside this adapter. An incomplete reply is not a miss.
    internal static class SelectionWorkerProtocol
    {
        private const int RequestLimit = 8192;
        private const int ResultLimit = 2 * 1024 * 1024;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        internal static void WriteRequest(Stream stream, SelectionRequest request)
        {
            Write(stream, new Dictionary<string, object>(9) {
                { "frame", request.Frame.ToInt64() }, { "pid", request.Pid }, { "process", request.ProcessName },
                { "ax", request.Anchor.X }, { "ay", request.Anchor.Y }, { "dx", request.Down.X }, { "dy", request.Down.Y },
                { "trigger", (int)request.Trigger }, { "pane", request.Pane }
            }, RequestLimit);
        }

        internal static SelectionRequest ReadRequest(Stream stream, bool firstFrame)
        {
            var data = Read(stream, RequestLimit, firstFrame);
            int trigger = (int)data["trigger"];
            if (trigger < (int)CaptureTrigger.Drag || trigger > (int)CaptureTrigger.Hotkey ||
                !(data["process"] is string) || !(data["pane"] is string)) throw new InvalidDataException();
            return new SelectionRequest {
                Frame = new IntPtr(Convert.ToInt64(data["frame"])), Pid = Convert.ToUInt32(data["pid"]),
                ProcessName = Json.Str(data, "process"), Pane = Json.Str(data, "pane"),
                Anchor = new Native.POINT((int)data["ax"], (int)data["ay"]),
                Down = new Native.POINT((int)data["dx"], (int)data["dy"]),
                Trigger = (CaptureTrigger)(int)data["trigger"]
            };
        }

        internal static void WriteResult(Stream stream, SelectionResult result)
        {
            string path;
            switch (result.Status)
            {
                case SelectionStatus.Success: path = result.Path; break;
                case SelectionStatus.Empty: path = result.Path == "wps" ? "wps" : "no-selection"; break;
                case SelectionStatus.Unsupported: path = "no-selection"; break;
                case SelectionStatus.Stale: path = "stale"; break;
                case SelectionStatus.Timeout: path = "timeout"; break;
                case SelectionStatus.Busy: path = result.Path == "uia-search-limit" ? result.Path : "busy"; break;
                case SelectionStatus.Cancelled: path = "cancelled"; break;
                case SelectionStatus.Blocked:
                    path = result.Path == "password" || result.Path == "non-client" ? result.Path : "excluded";
                    break;
                case SelectionStatus.ProviderError:
                    path = result.Path == "hit-test-failed" ? result.Path : "provider-error";
                    break;
                case SelectionStatus.WorkerCrashed: path = "worker-error"; break;
                default: path = "provider-error"; break;
            }
            Write(stream, new Dictionary<string, object>(5) {
                { "Path", path }, { "Text", result.Text }, { "Stale", result.Status == SelectionStatus.Stale },
                { "SelectionKnown", result.Status != SelectionStatus.Unsupported }, { "ElapsedMs", result.ElapsedMs }
            }, ResultLimit);
        }

        internal static SelectionResult ReadResult(Stream stream)
        {
            var reply = Read(stream, ResultLimit);
            string path = reply["Path"] as string, text = reply["Text"] as string;
            if (string.IsNullOrEmpty(path) || path.Length > 80 || text == null || text.Length > SelectionResult.MaxTextChars
                || !(reply["Stale"] is bool) || !(reply["SelectionKnown"] is bool)) throw new InvalidDataException();
            if ((bool)reply["Stale"]) return SelectionResult.Miss(SelectionStatus.Stale);
            switch (path)
            {
                case "no-selection":
                    if (text.Length != 0) throw new InvalidDataException();
                    return SelectionResult.Miss((bool)reply["SelectionKnown"] ? SelectionStatus.Empty : SelectionStatus.Unsupported, path);
                case "stale": return SelectionResult.Miss(SelectionStatus.Stale);
                case "timeout": return SelectionResult.Miss(SelectionStatus.Timeout, "provider-timeout");
                case "worker-error": return SelectionResult.Miss(SelectionStatus.WorkerCrashed);
                case "uia-search-limit":
                case "busy": return SelectionResult.Miss(SelectionStatus.Busy, path);
                case "cancelled": return SelectionResult.Miss(SelectionStatus.Cancelled);
                case "hit-test-failed":
                case "provider-error": return SelectionResult.Miss(SelectionStatus.ProviderError, path);
                case "password":
                case "non-client":
                case "excluded": return SelectionResult.Miss(SelectionStatus.Blocked, path);
                default: return SelectionResult.FromText(text, path);
            }
        }

        // A length prefix avoids newline/encoding ambiguity and bounds IPC memory.
        private static void Write(Stream stream, object packet, int limit)
        {
            byte[] data = Utf8.GetBytes(Json.Serialize(packet));
            if (data.Length > limit) throw new InvalidDataException();
            byte[] size = BitConverter.GetBytes(data.Length);
            stream.Write(size, 0, size.Length);
            stream.Write(data, 0, data.Length);
            stream.Flush();
        }

        private static Dictionary<string, object> Read(Stream stream, int limit, bool allowUtf8Preamble = false)
        {
            var reader = new BinaryReader(stream, Utf8, true);
            int size = reader.ReadInt32();
            // On a UTF-8 console .NET Framework can flush the StandardInput
            // writer's preamble before the parent writes to BaseStream.
            // EF BB BF cannot begin a valid little-endian request length.
            if (allowUtf8Preamble && (size & 0x00ffffff) == 0x00bfbbef)
            {
                // The fourth byte is already the low byte of the real length.
                size = (int)((uint)size >> 24) | (reader.ReadByte() << 8) |
                    (reader.ReadByte() << 16) | (reader.ReadByte() << 24);
            }
            if (size <= 0 || size > limit) throw new InvalidDataException();
            byte[] data = reader.ReadBytes(size);
            if (data.Length != size) throw new EndOfStreamException();
            var packet = Json.ParseObject(Utf8.GetString(data));
            if (packet == null) throw new InvalidDataException();
            return packet;
        }
    }
}
