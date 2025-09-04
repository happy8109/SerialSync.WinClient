using System;
using System.Collections.Generic;

namespace SerialSync.WinClient.Protocol
{
    internal sealed class ProtocolHandler
    {
        private readonly List<byte> _rx = new List<byte>(8192);

        public event Action<byte[]> OnTextReceived;
        public event Action<byte, string> OnFileRequest; // (reqId, metaJson)
        public event Action<byte> OnFileAccept; // (reqId)
        public event Action<byte, string> OnFileReject; // (reqId, reason)
        public event Action<byte, ushort, ushort, byte[]> OnDataChunk; // (reqId, seq, total, data)
        public event Action<byte, ushort> OnAck; // (reqId, seq)
        public event Action<byte, ushort> OnRetry; // (reqId, seq)

        public void Feed(byte[] bytes)
        {
            _rx.AddRange(bytes);
            ProcessBuffer();
        }

        private void ProcessBuffer()
        {
            while (true)
            {
                int start = _rx.IndexOf(0xAA);
                if (start < 0) { _rx.Clear(); return; }
                if (start > 0) _rx.RemoveRange(0, start);
                if (_rx.Count < 2) return;

                byte typeOrLen = _rx[1];

                // 优先解析文件会话控制: FILE_REQ(0x10)/FILE_ACCEPT(0x11)/FILE_REJECT(0x12)
                if (_rx.Count >= 4 && (typeOrLen == 0x10 || typeOrLen == 0x11 || typeOrLen == 0x12))
                {
                    int metaLen = _rx[3];
                    int needCtrl = 4 + metaLen + 1; // +checksum
                    if (_rx.Count < needCtrl) return;
                    var frame = _rx.GetRange(0, needCtrl).ToArray();
                    _rx.RemoveRange(0, needCtrl);
                    if (ValidateFileCtrlFrame(frame))
                    {
                        byte type = frame[1];
                        byte reqId = frame[2];
                        byte lenMeta = frame[3];
                        var meta = lenMeta > 0 ? System.Text.Encoding.UTF8.GetString(frame, 4, lenMeta) : string.Empty;
                        if (type == 0x10) OnFileRequest?.Invoke(reqId, meta);
                        else if (type == 0x11) OnFileAccept?.Invoke(reqId);
                        else if (type == 0x12) OnFileReject?.Invoke(reqId, meta);
                    }
                    continue;
                }

                // 分块数据/ACK/RETRY: [0xAA][TYPE][REQ_ID][SEQ(2)][TOTAL(2)][LEN(2)][DATA][CHECKSUM]
                if (_rx.Count >= 9 && (typeOrLen == 0x01 || typeOrLen == 0x02 || typeOrLen == 0x03))
                {
                    int len = (_rx[7] << 8) | _rx[8];
                    int needChunk = 9 + len + 1;
                    if (_rx.Count < needChunk) return;
                    var frame = _rx.GetRange(0, needChunk).ToArray();
                    _rx.RemoveRange(0, needChunk);
                    if (ValidateChunkFrame(frame))
                    {
                        byte type = frame[1];
                        byte reqId = frame[2];
                        ushort seq = (ushort)((frame[3] << 8) | frame[4]);
                        ushort total = (ushort)((frame[5] << 8) | frame[6]);
                        ushort dataLen = (ushort)((frame[7] << 8) | frame[8]);
                        var data = dataLen > 0 ? SubArray(frame, 9, dataLen) : new byte[0];
                        if (type == 0x01) OnDataChunk?.Invoke(reqId, seq, total, data);
                        else if (type == 0x02) OnAck?.Invoke(reqId, seq);
                        else if (type == 0x03) OnRetry?.Invoke(reqId, seq);
                    }
                    continue;
                }

                // 短包 [0xAA][LEN][DATA][CHECKSUM]
                {
                    int len = _rx[1];
                    if (len > 200) { _rx.RemoveAt(0); continue; }
                    int need = 3 + len;
                    if (_rx.Count < need) return;
                    var frame = _rx.GetRange(0, need).ToArray();
                    _rx.RemoveRange(0, need);
                    if (ValidateShortFrame(frame))
                    {
                        var data = new byte[len];
                        Buffer.BlockCopy(frame, 2, data, 0, len);
                        OnTextReceived?.Invoke(data);
                    }
                }
            }
        }

        private static bool ValidateShortFrame(byte[] frame)
        {
            if (frame.Length < 3) return false;
            byte len = frame[1];
            int sum = 0;
            for (int i = 0; i < len; i++) sum = (sum + frame[2 + i]) & 0xFF;
            byte checksum = (byte)sum;
            return frame[frame.Length - 1] == checksum;
        }

        private static bool ValidateFileCtrlFrame(byte[] frame)
        {
            if (frame.Length < 5) return false; // AA TYPE REQ LEN CK
            byte metaLen = frame[3];
            if (frame.Length != 4 + metaLen + 1) return false;
            int sum = 0;
            // 校验覆盖 TYPE(1), REQ_ID(1), LEN(1), META(N)
            for (int i = 1; i < frame.Length - 1; i++) sum = (sum + frame[i]) & 0xFF;
            byte checksum = (byte)sum;
            return frame[frame.Length - 1] == checksum;
        }

        private static bool ValidateChunkFrame(byte[] frame)
        {
            if (frame.Length < 10) return false; // 至少 AA TYPE REQ SEQ(2) TOTAL(2) LEN(2) CK
            int len = (frame[7] << 8) | frame[8];
            if (frame.Length != 9 + len + 1) return false;
            int sum = 0;
            // 校验 TYPE..LEN + DATA（不含 0xAA）
            for (int i = 1; i < frame.Length - 1; i++) sum = (sum + frame[i]) & 0xFF;
            byte checksum = (byte)sum;
            return frame[frame.Length - 1] == checksum;
        }

        private static byte[] SubArray(byte[] src, int index, int count)
        {
            var dst = new byte[count];
            Buffer.BlockCopy(src, index, dst, 0, count);
            return dst;
        }

        public static byte[] PackShort(byte[] data)
        {
            if (data == null) throw new ArgumentNullException("data");
            if (data.Length > 200) throw new ArgumentOutOfRangeException("data");
            int sum = 0;
            for (int i = 0; i < data.Length; i++) sum = (sum + data[i]) & 0xFF;
            var buf = new byte[3 + data.Length];
            buf[0] = 0xAA;
            buf[1] = (byte)data.Length;
            Buffer.BlockCopy(data, 0, buf, 2, data.Length);
            buf[buf.Length - 1] = (byte)sum;
            return buf;
        }

        // FILE_REQ: [0xAA][0x10][REQ_ID][LEN][META_JSON][CHECKSUM]
        public static byte[] PackFileReq(byte reqId, string metaJsonUtf8)
        {
            var meta = string.IsNullOrEmpty(metaJsonUtf8) ? new byte[0] : System.Text.Encoding.UTF8.GetBytes(metaJsonUtf8);
            if (meta.Length > 255) throw new ArgumentOutOfRangeException("metaJsonUtf8");
            var buf = new byte[4 + meta.Length + 1];
            buf[0] = 0xAA; buf[1] = 0x10; buf[2] = reqId; buf[3] = (byte)meta.Length;
            if (meta.Length > 0) Buffer.BlockCopy(meta, 0, buf, 4, meta.Length);
            int sum = 0;
            for (int i = 1; i < buf.Length - 1; i++) sum = (sum + buf[i]) & 0xFF;
            buf[buf.Length - 1] = (byte)sum;
            return buf;
        }

        public static byte[] PackFileAccept(byte reqId)
        {
            var buf = new byte[5]; // AA 11 REQ 00 CK
            buf[0] = 0xAA; buf[1] = 0x11; buf[2] = reqId; buf[3] = 0;
            int sum = (0x11 + reqId + 0) & 0xFF;
            buf[4] = (byte)sum;
            return buf;
        }

        public static byte[] PackFileReject(byte reqId, string reasonUtf8)
        {
            var reason = string.IsNullOrEmpty(reasonUtf8) ? new byte[0] : System.Text.Encoding.UTF8.GetBytes(reasonUtf8);
            if (reason.Length > 255) throw new ArgumentOutOfRangeException("reasonUtf8");
            var buf = new byte[4 + reason.Length + 1];
            buf[0] = 0xAA; buf[1] = 0x12; buf[2] = reqId; buf[3] = (byte)reason.Length;
            if (reason.Length > 0) Buffer.BlockCopy(reason, 0, buf, 4, reason.Length);
            int sum = 0;
            for (int i = 1; i < buf.Length - 1; i++) sum = (sum + buf[i]) & 0xFF;
            buf[buf.Length - 1] = (byte)sum;
            return buf;
        }

        // DATA/ACK/RETRY with reqId: [0xAA][TYPE][REQ_ID][SEQ(2)][TOTAL(2)][LEN(2)][DATA][CHECKSUM]
        public static byte[] PackChunk(byte type, byte reqId, ushort seq, ushort total, byte[] data)
        {
            if (!(type == 0x01 || type == 0x02 || type == 0x03)) throw new ArgumentOutOfRangeException("type");
            ushort len = (ushort)((data != null) ? data.Length : 0);
            var buf = new byte[9 + len + 1];
            buf[0] = 0xAA; buf[1] = type; buf[2] = reqId;
            buf[3] = (byte)(seq >> 8); buf[4] = (byte)(seq & 0xFF);
            buf[5] = (byte)(total >> 8); buf[6] = (byte)(total & 0xFF);
            buf[7] = (byte)(len >> 8); buf[8] = (byte)(len & 0xFF);
            if (len > 0) Buffer.BlockCopy(data, 0, buf, 9, len);
            int sum = 0;
            for (int i = 1; i < buf.Length - 1; i++) sum = (sum + buf[i]) & 0xFF;
            buf[buf.Length - 1] = (byte)sum;
            return buf;
        }
    }
}


