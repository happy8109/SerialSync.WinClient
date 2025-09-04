using System;
using System.IO.Ports;
using System.Threading;
using SerialSync.WinClient.Infrastructure;

namespace SerialSync.WinClient.Transport
{
    internal sealed class SerialTransport : IDisposable
    {
        private readonly SerialPort _port = new SerialPort();
        private Thread _readerThread;
        private volatile bool _running;

        public event Action<byte[]> OnBytesReceived;
        public event Action<bool> OnConnectionChanged;
        public bool IsOpen => _port.IsOpen;

        public void Open(string portName, int baudRate, int dataBits, int stopBits, Parity parity, bool rtsCts)
        {
            if (IsOpen) Close();
            _port.PortName = portName;
            _port.BaudRate = baudRate;
            _port.DataBits = dataBits;
            _port.StopBits = stopBits == 2 ? StopBits.Two : StopBits.One;
            _port.Parity = parity;
            // 常见设备需要 DTR 置位；如使用硬件流控，也显式置位 RTS
            _port.DtrEnable = true;
            _port.RtsEnable = rtsCts;
            _port.ReadTimeout = 50;
            _port.WriteTimeout = 2000;
            _port.Handshake = rtsCts ? Handshake.RequestToSend : Handshake.None;
            _port.Open();
            _running = true;
            _readerThread = new Thread(ReadLoop) { IsBackground = true, Name = "SerialReader" };
            _readerThread.Start();
            OnConnectionChanged?.Invoke(true);
            Logger.Info($"Serial opened: {portName} {baudRate}");
        }

        public void Close()
        {
            _running = false;
            try { _port.Close(); } catch { }
            OnConnectionChanged?.Invoke(false);
            Logger.Info("Serial closed");
        }

        public void Write(byte[] data)
        {
            if (!_port.IsOpen) throw new InvalidOperationException("Serial not open");
            try
            {
                _port.Write(data, 0, data.Length);
                Logger.Debug($"TX {data.Length} bytes: " + ToHexPreview(data));
            }
            catch (Exception ex)
            {
                Logger.Error("Serial write error", ex);
                throw;
            }
        }

        private void ReadLoop()
        {
            var buf = new byte[4096];
            while (_running)
            {
                try
                {
                    int n = _port.Read(buf, 0, buf.Length);
                    if (n > 0)
                    {
                        var copy = new byte[n];
                        Buffer.BlockCopy(buf, 0, copy, 0, n);
                        Logger.Debug($"RX {n} bytes: " + ToHexPreview(copy));
                        OnBytesReceived?.Invoke(copy);
                    }
                    else
                    {
                        Thread.Sleep(10);
                    }
                }
                catch (TimeoutException)
                {
                }
                catch (Exception ex)
                {
                    Logger.Error("Serial read error", ex);
                    Thread.Sleep(100);
                }
            }
        }

        public void Dispose()
        {
            try { Close(); } catch { }
            _port.Dispose();
        }

        private static string ToHexPreview(byte[] data)
        {
            int previewLen = data.Length < 32 ? data.Length : 32;
            char[] hex = new char[previewLen * 2];
            const string digits = "0123456789ABCDEF";
            for (int i = 0; i < previewLen; i++)
            {
                byte b = data[i];
                hex[i * 2] = digits[(b >> 4) & 0xF];
                hex[i * 2 + 1] = digits[b & 0xF];
            }
            string suffix = data.Length > previewLen ? $"...(+{data.Length - previewLen})" : string.Empty;
            return new string(hex) + suffix;
        }
    }
}


