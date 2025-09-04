using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using SerialSync.WinClient.Config;
using SerialSync.WinClient.Infrastructure;
using SerialSync.WinClient.Protocol;

namespace SerialSync.WinClient.Transport
{
    internal sealed class FileTransferService : IDisposable
    {
        private readonly SerialTransport _transport;
        private readonly ProtocolHandler _protocol;
        private readonly SyncConfig _sync;

        private readonly Dictionary<byte, ReceiveSession> _receiveSessions = new Dictionary<byte, ReceiveSession>();
        private readonly object _sendLock = new object();
        private byte _nextReqId = 1;

        public event Action<string> OnInfo;
        public event Action<string> OnError;
        public event Action<int> OnSendPercent;
        public event Action<int> OnRecvPercent;

        public FileTransferService(SerialTransport transport, ProtocolHandler protocol, SyncConfig sync)
        {
            _transport = transport;
            _protocol = protocol;
            _sync = sync ?? new SyncConfig();

            _protocol.OnFileRequest += HandleFileRequest;
            _protocol.OnFileAccept += HandleFileAccept;
            _protocol.OnFileReject += HandleFileReject;
            _protocol.OnDataChunk += HandleDataChunk;
            _protocol.OnAck += HandleAck;
        }

        public void Dispose()
        {
        }

        public void SendFile(string filePath, bool requireConfirm)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                throw new FileNotFoundException("文件不存在", filePath);
            }

            byte reqId;
            lock (_sendLock)
            {
                if (_nextReqId == 0) _nextReqId = 1;
                reqId = _nextReqId++;
            }

            var fi = new FileInfo(filePath);
            var meta = new
            {
                name = fi.Name,
                size = fi.Length,
                requireConfirm = requireConfirm
            };
            var metaJson = Newtonsoft.Json.JsonConvert.SerializeObject(meta);
            var pkt = ProtocolHandler.PackFileReq(reqId, metaJson);
            _transport.Write(pkt);
            OnInfo?.Invoke("已发送文件请求: " + metaJson);

            if (!requireConfirm)
            {
                // 无需确认，直接开始发送
                StartSendChunks(reqId, File.ReadAllBytes(filePath));
            }
            else
            {
                // 等待对端同意，由 OnFileAccept 触发开始
                _pendingSend = new PendingSend { ReqId = reqId, Path = filePath };
            }
        }

        private PendingSend _pendingSend;

        private void HandleFileAccept(byte reqId)
        {
            if (_pendingSend != null && _pendingSend.ReqId == reqId)
            {
                var bytes = File.ReadAllBytes(_pendingSend.Path);
                StartSendChunks(reqId, bytes);
                _pendingSend = null;
            }
        }

        private void HandleFileReject(byte reqId, string reason)
        {
            if (_pendingSend != null && _pendingSend.ReqId == reqId)
            {
                OnError?.Invoke("对端拒绝接收: " + reason);
                _pendingSend = null;
            }
        }

        private void StartSendChunks(byte reqId, byte[] fileBytes)
        {
            new Thread(() =>
            {
                try
                {
                    var data = _sync.Compression ? DeflateCompress(fileBytes) : fileBytes;
                    int chunkSize = _sync.ChunkSize;
                    if (chunkSize < 1) chunkSize = 512;
                    int total = (data.Length + chunkSize - 1) / chunkSize;
                    int sentBytes = 0;
                    for (ushort seq = 0; seq < total; seq++)
                    {
                        int offset = seq * chunkSize;
                        int len = Math.Min(chunkSize, data.Length - offset);
                        var chunk = new byte[len];
                        Buffer.BlockCopy(data, offset, chunk, 0, len);

                        int retries = 0;
                        while (true)
                        {
                            var pkt = ProtocolHandler.PackChunk(0x01, reqId, seq, (ushort)total, chunk);
                            _transport.Write(pkt);
                            if (WaitForAck(reqId, seq, _sync.Timeout)) break;
                            retries++;
                            if (retries >= _sync.RetryAttempts) throw new Exception("块发送失败，重试用尽 seq=" + seq);
                        }

                        sentBytes += len;
                        int percent = (int)Math.Round(((seq + 1) * 100.0) / total);
                        OnSendPercent?.Invoke(percent);
                    }
                    OnInfo?.Invoke("文件发送完成");
                }
                catch (Exception ex)
                {
                    Logger.Error("Send chunks error", ex);
                    OnError?.Invoke(ex.Message);
                }
            }) { IsBackground = true, Name = "FileSender" }.Start();
        }

        private volatile ushort _lastAckSeq;
        private volatile byte _lastAckReqId;
        private volatile int _lastAckTick;

        private void HandleAck(byte reqId, ushort seq)
        {
            _lastAckReqId = reqId;
            _lastAckSeq = seq;
            _lastAckTick = Environment.TickCount;
        }

        private bool WaitForAck(byte reqId, ushort seq, int timeoutMs)
        {
            int start = Environment.TickCount;
            while (Environment.TickCount - start < timeoutMs)
            {
                if (_lastAckReqId == reqId && _lastAckSeq == seq)
                {
                    return true;
                }
                Thread.Sleep(5);
            }
            return false;
        }

        private void HandleFileRequest(byte reqId, string metaJson)
        {
            try
            {
                // 简化：若配置 autoAccept=true，立即同意并创建接收会话
                var accept = true;
                if (accept)
                {
                    var acceptPkt = ProtocolHandler.PackFileAccept(reqId);
                    _transport.Write(acceptPkt);
                    _receiveSessions[reqId] = new ReceiveSession();
                    OnInfo?.Invoke("已接受文件: req=" + reqId + " meta=" + metaJson);
                }
                else
                {
                    var rejectPkt = ProtocolHandler.PackFileReject(reqId, "rejected");
                    _transport.Write(rejectPkt);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("HandleFileRequest error", ex);
            }
        }

        private void HandleDataChunk(byte reqId, ushort seq, ushort total, byte[] data)
        {
            try
            {
                ReceiveSession s;
                if (!_receiveSessions.TryGetValue(reqId, out s))
                {
                    s = new ReceiveSession();
                    _receiveSessions[reqId] = s;
                }
                s.Total = total;
                s.AddChunk(seq, data);

                // 立即回 ACK
                var ack = ProtocolHandler.PackChunk(0x02, reqId, seq, 0, new byte[0]);
                _transport.Write(ack);

                int percent = (int)Math.Round(((s.ReceivedCount) * 100.0) / total);
                OnRecvPercent?.Invoke(percent);

                if (s.ReceivedCount == total)
                {
                    var all = s.Build();
                    var final = _sync.Compression ? DeflateDecompress(all) : all;
                    var savePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "received_files", "recv_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                    Directory.CreateDirectory(Path.GetDirectoryName(savePath));
                    File.WriteAllBytes(savePath, final);
                    OnInfo?.Invoke("文件接收完成: " + savePath);
                    _receiveSessions.Remove(reqId);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("HandleDataChunk error", ex);
            }
        }

        private static byte[] DeflateCompress(byte[] input)
        {
            using (var ms = new MemoryStream())
            {
                using (var ds = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionLevel.Fastest, true))
                {
                    ds.Write(input, 0, input.Length);
                }
                return ms.ToArray();
            }
        }

        private static byte[] DeflateDecompress(byte[] input)
        {
            using (var inMs = new MemoryStream(input))
            using (var ds = new System.IO.Compression.DeflateStream(inMs, System.IO.Compression.CompressionMode.Decompress))
            using (var outMs = new MemoryStream())
            {
                ds.CopyTo(outMs);
                return outMs.ToArray();
            }
        }

        private sealed class PendingSend
        {
            public byte ReqId;
            public string Path;
        }

        private sealed class ReceiveSession
        {
            private readonly Dictionary<ushort, byte[]> _chunks = new Dictionary<ushort, byte[]>();
            public ushort Total { get; set; }
            public int ReceivedCount { get { return _chunks.Count; } }

            public void AddChunk(ushort seq, byte[] data)
            {
                // 幂等：重复块直接覆盖/忽略
                _chunks[seq] = data ?? new byte[0];
            }

            public byte[] Build()
            {
                using (var ms = new MemoryStream())
                {
                    for (ushort i = 0; i < Total; i++)
                    {
                        byte[] part;
                        if (!_chunks.TryGetValue(i, out part)) part = new byte[0];
                        if (part.Length > 0) ms.Write(part, 0, part.Length);
                    }
                    return ms.ToArray();
                }
            }
        }
    }
}


