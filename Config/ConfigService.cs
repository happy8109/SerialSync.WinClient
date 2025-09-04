using System;
using System.IO;
using Newtonsoft.Json;

namespace SerialSync.WinClient.Config
{
    internal sealed class AppConfig
    {
        public SerialConfig Serial { get; set; } = new SerialConfig();
        public SyncConfig Sync { get; set; } = new SyncConfig();
        public string LogLevel { get; set; } = "info";
        public string SaveDir { get; set; } = "./received_files";
    }

    internal sealed class SerialConfig
    {
        public string Port { get; set; } = "COM3";
        public int BaudRate { get; set; } = 115200;
        public int DataBits { get; set; } = 8;
        public int StopBits { get; set; } = 1;
        public string Parity { get; set; } = "none";
        public bool AutoReconnect { get; set; } = true;
        public int ReconnectInterval { get; set; } = 3000;
        public int MaxReconnectAttempts { get; set; } = 5;
        public bool RtsCts { get; set; } = false;
    }

    internal sealed class SyncConfig
    {
        public int ChunkSize { get; set; } = 1024;
        public int Timeout { get; set; } = 500;
        public int RetryAttempts { get; set; } = 8;
        public bool Compression { get; set; } = false;
        public bool AutoAccept { get; set; } = true;
        public int ConfirmTimeout { get; set; } = 15000;
    }

    internal static class ConfigService
    {
        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            MissingMemberHandling = MissingMemberHandling.Ignore,
            NullValueHandling = NullValueHandling.Ignore,
            Formatting = Formatting.Indented
        };

        public static string GetPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
        }

        public static AppConfig Load()
        {
            var path = GetPath();
            if (!File.Exists(path))
            {
                var cfg = new AppConfig();
                Save(cfg);
                return cfg;
            }
            var json = File.ReadAllText(path);
            var c = JsonConvert.DeserializeObject<AppConfig>(json, JsonSettings) ?? new AppConfig();
            return c;
        }

        public static void Save(AppConfig c)
        {
            var path = GetPath();
            var json = JsonConvert.SerializeObject(c, JsonSettings);
            File.WriteAllText(path, json);
        }
    }
}


