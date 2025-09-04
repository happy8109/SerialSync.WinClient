using System;
using System.IO.Ports;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Windows.Forms;
using SerialSync.WinClient.Infrastructure;
using SerialSync.WinClient.Transport;
using SerialSync.WinClient.Protocol;
using SerialSync.WinClient.Config;

namespace SerialSync.WinClient.UI
{
    public partial class MainForm : Form
    {
        private SerialTransport _transport;
        private ProtocolHandler _protocol;
        private AppConfig _config;
        private FileTransferService _fileSvc;

        public MainForm()
        {
            InitializeComponent();
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
            try
            {
                _config = ConfigService.Load();
                Logger.MinimumLevel = _config != null ? _config.LogLevel : "info";
                var saveDir = _config != null ? _config.SaveDir : "./received_files";
                try { System.IO.Directory.CreateDirectory(saveDir); } catch { }

                var ports = SerialPort.GetPortNames().OrderBy(p => p).ToArray();
                cboPort.Items.Clear();
                cboPort.Items.AddRange(ports);
                if (ports.Length > 0)
                {
                    cboPort.SelectedIndex = 0;
                }

                _transport = new SerialTransport();
                _transport.OnBytesReceived += bytes =>
                {
                    if (_protocol != null) _protocol.Feed(bytes);
                };
                _transport.OnConnectionChanged += connected =>
                {
                    BeginInvoke((MethodInvoker)(() => AppendLog(connected ? "已连接" : "已断开")));
                };

                _protocol = new ProtocolHandler();
                _protocol.OnTextReceived += data =>
                {
                    var text = TextDecoder.TryDecodeText(data);
                    BeginInvoke((MethodInvoker)(() => AppendLog("收到文本: " + text)));
                };

                _fileSvc = new FileTransferService(_transport, _protocol, _config != null ? _config.Sync : new SyncConfig());
                _fileSvc.OnInfo += msg => BeginInvoke((MethodInvoker)(() => AppendLog(msg)));
                _fileSvc.OnError += msg => BeginInvoke((MethodInvoker)(() => AppendLog("错误: " + msg)));
                _fileSvc.OnSendPercent += p => BeginInvoke((MethodInvoker)(() => AppendLog($"发送进度: {p}%")));
                _fileSvc.OnRecvPercent += p => BeginInvoke((MethodInvoker)(() => AppendLog($"接收进度: {p}%")));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnConnect_Click(object sender, EventArgs e)
        {
            try
            {
                var portName = cboPort.Text;
                if (string.IsNullOrEmpty(portName)) { AppendLog("请选择串口"); return; }
                var s = _config.Serial;
                _transport.Open(portName, s.BaudRate, s.DataBits, SerialMapping.ToStopBitsInt(s.StopBits), SerialMapping.ToParity(s.Parity), s.RtsCts);
            }
            catch (Exception ex)
            {
                AppendLog("连接失败: " + ex.Message);
                Logger.Error("Connect failed", ex);
            }
        }

        private void btnDisconnect_Click(object sender, EventArgs e)
        {
            try { _transport.Close(); } catch { }
            AppendLog("断开连接");
        }

        private void btnSend_Click(object sender, EventArgs e)
        {
            try
            {
                var text = txtSend.Text ?? string.Empty;
                var data = System.Text.Encoding.UTF8.GetBytes(text);
                var packet = ProtocolHandler.PackShort(data);
                _transport.Write(packet);
                AppendLog("已发送文本");
            }
            catch (Exception ex)
            {
                AppendLog("发送失败: " + ex.Message);
                Logger.Error("Send failed", ex);
            }
        }

        private void btnSendFile_Click(object sender, EventArgs e)
        {
            try
            {
                var path = txtFilePath.Text ?? string.Empty;
                if (string.IsNullOrEmpty(path)) { AppendLog("请选择文件"); return; }
                _fileSvc.SendFile(path, _config != null && _config.Sync != null ? !_config.Sync.AutoAccept : false);
                AppendLog($"发送文件: {path}");
            }
            catch (Exception ex)
            {
                AppendLog("发送文件失败: " + ex.Message);
                Logger.Error("Send file failed", ex);
            }
        }

        private void AppendLog(string message)
        {
            txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        }

        
    }
}


