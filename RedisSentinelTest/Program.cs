/*
 * ============================================================
 *  Redis Sentinel / Single-Instance Bağlantı Test Konsolu
 *  Versiyon : 1.2.0
 *  Gereksinimler:
 *    dotnet add package StackExchange.Redis
 *    dotnet add package Microsoft.Extensions.Configuration
 *    dotnet add package Microsoft.Extensions.Configuration.Json
 *    dotnet add package Microsoft.Extensions.Configuration.CommandLine
 *    dotnet add package Microsoft.Extensions.Configuration.EnvironmentVariables
 *    dotnet add package Microsoft.Extensions.Configuration.Binder
 *
 *  Çalıştırma örnekleri:
 *    dotnet run                                   → appsettings.json
 *    dotnet run -- --environment UAT              → ortamı override et
 *    dotnet run -- --aclUsername admin --aclPassword s3cr3t
 *    dotnet run -- --configFile C:\diger.json     → farklı json dosyası
 * ============================================================
 */

using Microsoft.Extensions.Configuration;
using StackExchange.Redis;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace RedisSentinelTest
{
    static class Config
    {
        public static string Environment { get; private set; } = "PROD";
        public static string[] SentinelHosts { get; private set; } = Array.Empty<string>();
        public static int SentinelPort { get; private set; } = 26394;
        public static int RedisPort { get; private set; } = 6394;
        public static string MasterName { get; private set; } = "webmaster";
        public static string UatHost { get; private set; } = "";
        public static int UatPort { get; private set; } = 6394;
        public static string AclUsername { get; private set; } = "";
        public static string AclPassword { get; private set; } = "";
        public static int Database { get; private set; } = 0;
        public static string TestKeyPrefix { get; private set; } = "sentineltest:";
        public static int WriteCount { get; private set; } = 5;
        public static int ReadCount { get; private set; } = 5;
        public static int TtlSeconds { get; private set; } = 60;
        public static int ConnectTimeout { get; private set; } = 5000;
        public static int SyncTimeout { get; private set; } = 3000;
        public static int AsyncTimeout { get; private set; } = 3000;

        public static string LoadedFrom { get; private set; } = "";

        public static void Load(string[] args)
        {
            string configFile = "appsettings.json";

            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals("--configFile", StringComparison.OrdinalIgnoreCase))
                {
                    configFile = args[i + 1];
                    break;
                }
            }

            var basePath = AppContext.BaseDirectory;
            var fullConfigPath = Path.IsPathRooted(configFile)
                ? configFile
                : Path.Combine(basePath, configFile);

            var builder = new ConfigurationBuilder()
                .SetBasePath(basePath);

            if (File.Exists(fullConfigPath))
            {
                builder.AddJsonFile(fullConfigPath, optional: false, reloadOnChange: false);
                LoadedFrom = fullConfigPath;
            }
            else
            {
                throw new FileNotFoundException($"Config dosyası bulunamadı: {fullConfigPath}");
            }

            builder.AddEnvironmentVariables("REDIS_TEST_");

            var filteredArgs = new List<string>();
            for (int fi = 0; fi < args.Length; fi++)
            {
                if (args[fi].Equals("--configFile", StringComparison.OrdinalIgnoreCase))
                {
                    fi++;
                    continue;
                }

                filteredArgs.Add(args[fi]);
            }

            if (filteredArgs.Count > 0)
                builder.AddCommandLine(filteredArgs.ToArray());

            var cfg = builder.Build();

            Environment = cfg["environment"] ?? Environment;
            SentinelPort = GetInt(cfg, "sentinelPort", SentinelPort);
            RedisPort = GetInt(cfg, "redisPort", RedisPort);
            MasterName = cfg["masterName"] ?? MasterName;
            UatHost = cfg["uatHost"] ?? UatHost;
            UatPort = GetInt(cfg, "uatPort", UatPort);
            AclUsername = cfg["aclUsername"] ?? AclUsername;
            AclPassword = cfg["aclPassword"] ?? AclPassword;
            Database = GetInt(cfg, "database", Database);
            TestKeyPrefix = cfg["testKeyPrefix"] ?? TestKeyPrefix;
            WriteCount = GetInt(cfg, "writeCount", WriteCount);
            ReadCount = GetInt(cfg, "readCount", ReadCount);
            TtlSeconds = GetInt(cfg, "ttlSeconds", TtlSeconds);
            ConnectTimeout = GetInt(cfg, "connectTimeout", ConnectTimeout);
            SyncTimeout = GetInt(cfg, "syncTimeout", SyncTimeout);
            AsyncTimeout = GetInt(cfg, "asyncTimeout", AsyncTimeout);

            var sectionHosts = cfg.GetSection("sentinelHosts").Get<string[]>();
            if (sectionHosts != null && sectionHosts.Length > 0)
            {
                SentinelHosts = sectionHosts
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .ToArray();
            }
            else
            {
                var hostsRaw = cfg["sentinelHosts"];
                if (!string.IsNullOrWhiteSpace(hostsRaw))
                {
                    SentinelHosts = hostsRaw
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                }
            }
        }

        static int GetInt(IConfiguration cfg, string key, int fallback)
            => int.TryParse(cfg[key], out var v) ? v : fallback;
    }

    static class Log
    {
        static readonly object _lock = new();

        static void Write(string level, string msg, ConsoleColor color)
        {
            lock (_lock)
            {
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.Write($"[{DateTime.Now:HH:mm:ss.fff}] ");
                Console.ForegroundColor = color;
                Console.Write($"[{level,-5}] ");
                Console.ResetColor();
                Console.WriteLine(msg);
            }
        }

        public static void Info(string m) => Write("INFO", m, ConsoleColor.Cyan);
        public static void Ok(string m) => Write("OK", m, ConsoleColor.Green);
        public static void Warn(string m) => Write("WARN", m, ConsoleColor.Yellow);
        public static void Error(string m) => Write("ERROR", m, ConsoleColor.Red);

        public static void Step(string m)
        {
            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine($"  ══════ {m} ══════");
            Console.ResetColor();
        }

        public static void Header(string m)
        {
            Console.ForegroundColor = ConsoleColor.Magenta;
            Console.WriteLine(m);
            Console.ResetColor();
        }
    }

    class Program
    {
        static async Task Main(string[] args)
        {
            try
            {
                Config.Load(args);
            }
            catch (Exception ex)
            {
                Log.Error($"Config yüklenemedi: {ex.Message}");
                Console.WriteLine();
                Console.WriteLine("Çıkmak için bir tuşa basın...");
                Console.ReadKey();
                return;
            }

            PrintBanner();
            PrintConfig();

            try
            {
                if (Config.Environment.Equals("PROD", StringComparison.OrdinalIgnoreCase))
                    await RunSentinelTest();
                else
                    await RunSingleInstanceTest();
            }
            catch (Exception ex)
            {
                Log.Error($"Beklenmeyen hata: {ex.GetType().Name}: {ex.Message}");
                Log.Error(ex.StackTrace ?? "");
            }

            Console.WriteLine();
            Log.Info("Test tamamlandı. Çıkmak için bir tuşa basın...");
            Console.ReadKey();
        }

        static async Task RunSentinelTest()
        {
            Log.Step("SENTINEL BAĞLANTI TESTİ BAŞLIYOR");

            if (Config.SentinelHosts == null || Config.SentinelHosts.Length == 0)
            {
                Log.Error("SentinelHosts boş. appsettings.json içindeki sentinelHosts alanını kontrol edin.");
                return;
            }

            Log.Step("1/6 — Sentinel Node Erişilebilirlik Testi (TCP)");
            foreach (var host in Config.SentinelHosts)
                PingTcp(host, Config.SentinelPort, "Sentinel");

            Log.Step("2/6 — Redis Port Erişilebilirlik Testi (TCP)");
            foreach (var host in Config.SentinelHosts)
                PingTcp(host, Config.RedisPort, "Redis");

            Log.Step("3/6 — Raw Endpoint Tip Tespiti");
            await TestRawSentinelEndpoints();

            Log.Step("4/6 — StackExchange.Redis Sentinel Bağlantısı");
            var sentinel = await ConnectSentinelAsync();
            if (sentinel == null) return;

            Log.Step("5/6 — Master Bilgisi & Replikasyon Durumu");
            await QuerySentinelInfo(sentinel);

            var masterConn = await GetMasterConnectionAsync(sentinel);
            if (masterConn == null)
            {
                sentinel.Dispose();
                return;
            }

            Log.Step("6/6 — Okuma / Yazma Testi");
            await RunReadWriteTest(masterConn);

            masterConn.Dispose();
            sentinel.Dispose();
        }

        static async Task RunSingleInstanceTest()
        {
            Log.Step("SINGLE INSTANCE BAĞLANTI TESTİ BAŞLIYOR");

            Log.Step("1/3 — TCP Port Testi");
            PingTcp(Config.UatHost, Config.UatPort, "Redis");

            Log.Step("2/3 — StackExchange.Redis Bağlantısı");
            var options = BuildSingleOptions();

            Log.Info($"Bağlanıyor → {Config.UatHost}:{Config.UatPort}  DB:{Config.Database}");
            var sw = Stopwatch.StartNew();

            ConnectionMultiplexer conn;
            try
            {
                conn = await ConnectionMultiplexer.ConnectAsync(options);
                sw.Stop();
                Log.Ok($"Bağlantı başarılı ({sw.ElapsedMilliseconds} ms)");
            }
            catch (Exception ex)
            {
                Log.Error($"Bağlantı hatası: {ex.Message}");
                return;
            }

            AttachConnectionEvents(conn, "UAT");
            PrintServerInfo(conn, Config.UatHost, Config.UatPort);

            Log.Step("3/3 — Okuma / Yazma Testi");
            await RunReadWriteTest(conn);

            conn.Dispose();
        }

        static void PingTcp(string host, int port, string label)
        {
            Log.Info($"TCP bağlantı deneniyor → {host}:{port} ({label})");
            var sw = Stopwatch.StartNew();

            try
            {
                using var client = new System.Net.Sockets.TcpClient();
                var task = client.ConnectAsync(host, port);

                if (task.Wait(Config.ConnectTimeout))
                {
                    sw.Stop();
                    Log.Ok($"  ✓  {host}:{port}  ({sw.ElapsedMilliseconds} ms)");
                }
                else
                {
                    Log.Error($"  ✗  {host}:{port}  TIMEOUT ({Config.ConnectTimeout} ms)");
                }
            }
            catch (Exception ex)
            {
                Log.Error($"  ✗  {host}:{port}  HATA: {ex.Message}");
            }
        }

        static async Task TestRawSentinelEndpoints()
        {
            foreach (var host in Config.SentinelHosts)
            {
                try
                {
                    var opts = new ConfigurationOptions
                    {
                        User = Config.AclUsername,
                        Password = Config.AclPassword,
                        ConnectTimeout = Config.ConnectTimeout,
                        SyncTimeout = Config.SyncTimeout,
                        AsyncTimeout = Config.AsyncTimeout,
                        AbortOnConnectFail = false,
                        AllowAdmin = true
                    };

                    opts.EndPoints.Add(host, Config.SentinelPort);

                    Log.Info($"Raw endpoint test → {host}:{Config.SentinelPort}");

                    using var conn = await ConnectionMultiplexer.ConnectAsync(opts);

                    foreach (var ep in conn.GetEndPoints())
                    {
                        var server = conn.GetServer(ep);
                        Log.Info($"  Endpoint:{ep}  ServerType:{server.ServerType}  IsConnected:{server.IsConnected}");
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn($"  Raw test hata → {host}:{Config.SentinelPort}  {ex.Message}");
                }
            }
        }
        static async Task<ConnectionMultiplexer?> ConnectSentinelAsync()
        {
            if (Config.SentinelHosts == null || Config.SentinelHosts.Length == 0)
            {
                Log.Error("Sentinel endpoint listesi boş.");
                return null;
            }

            var options = new ConfigurationOptions
            {
                CommandMap = CommandMap.Sentinel,
                TieBreaker = "",
                ConnectTimeout = Config.ConnectTimeout,
                SyncTimeout = Config.SyncTimeout,
                AsyncTimeout = Config.AsyncTimeout,
                AbortOnConnectFail = false,
                AllowAdmin = true
            };

            if (!string.IsNullOrWhiteSpace(Config.AclUsername))
                options.User = Config.AclUsername;

            if (!string.IsNullOrWhiteSpace(Config.AclPassword))
                options.Password = Config.AclPassword;

            foreach (var host in Config.SentinelHosts)
            {
                if (!string.IsNullOrWhiteSpace(host))
                    options.EndPoints.Add(host.Trim(), Config.SentinelPort);
            }

            Log.Info($"Sentinel endpoint sayısı: {options.EndPoints.Count}");
            Log.Info($"Sentinel hostlar: {string.Join(", ", Config.SentinelHosts)}");
            Log.Info($"Master adı: {Config.MasterName}");

            try
            {
                var sw = Stopwatch.StartNew();
                var conn = await ConnectionMultiplexer.ConnectAsync(options);
                sw.Stop();

                AttachConnectionEvents(conn, "SENTINEL");
                Log.Ok($"Sentinel bağlantısı kuruldu ({sw.ElapsedMilliseconds} ms)");
                return conn;
            }
            catch (Exception ex)
            {
                Log.Error($"Sentinel bağlantı hatası: {ex.Message}");
                return null;
            }
        }

        static string GetValue(KeyValuePair<string, string>[] items, string key)
        {
            foreach (var item in items)
            {
                if (string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase))
                    return item.Value ?? "";
            }

            return "";
        }

        static async Task QuerySentinelInfo(ConnectionMultiplexer sentinel)
        {
            foreach (var ep in sentinel.GetEndPoints())
            {
                var server = sentinel.GetServer(ep);
                Log.Info($"Sentinel endpoint: {ep}  IsConnected:{server.IsConnected}");

                try
                {
                    var masters = await server.SentinelMastersAsync();
                    foreach (var m in masters)
                    {
                        var name = GetValue(m, "name");
                        var ip = GetValue(m, "ip");
                        var port = GetValue(m, "port");
                        var flags = GetValue(m, "flags");
                        var numSlaves = GetValue(m, "num-slaves");

                        Log.Ok($"  Master → name:{name}  ip:{ip}:{port}  flags:{flags}  numslaves:{numSlaves}");
                    }

                    var replicas = await server.SentinelReplicasAsync(Config.MasterName);
                    foreach (var r in replicas)
                    {
                        var ip = GetValue(r, "ip");
                        var port = GetValue(r, "port");
                        var flags = GetValue(r, "flags");
                        var masterLinkStatus = GetValue(r, "master-link-status");

                        Log.Info($"  Replica → ip:{ip}:{port}  flags:{flags}  master-link-status:{masterLinkStatus}");
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn($"  Sentinel info alınamadı: {ex.Message}");
                }
            }
        }

        static async Task<ConnectionMultiplexer?> GetMasterConnectionAsync(ConnectionMultiplexer sentinel)
        {
            Log.Info("Sentinel üzerinden master bağlantısı alınıyor...");

            var resolved = await ResolveMasterEndpointAsync(sentinel);
            if (resolved == null)
            {
                Log.Error("Hiçbir Sentinel endpoint'inden master bilgisi alınamadı.");
                return null;
            }

            var host = resolved.Address.ToString();
            var port = resolved.Port;

            Log.Ok($"Master bulundu → {host}:{port}");

            var masterOptions = BuildSingleOptions(host, port);

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    var sw = Stopwatch.StartNew();
                    var masterConn = await ConnectionMultiplexer.ConnectAsync(masterOptions);
                    sw.Stop();

                    AttachConnectionEvents(masterConn, $"MASTER {host}:{port}");
                    Log.Ok($"Master'a doğrudan bağlantı kuruldu ({sw.ElapsedMilliseconds} ms)  deneme:{attempt}");
                    PrintServerInfo(masterConn, host, port);

                    return masterConn;
                }
                catch (Exception ex)
                {
                    Log.Warn($"Master bağlantı denemesi başarısız ({attempt}/3): {ex.Message}");
                    if (attempt < 3)
                        await Task.Delay(750 * attempt);
                }
            }

            Log.Error("Master'a bağlantı kurulamadı.");
            return null;
        }

        static async Task<IPEndPoint?> ResolveMasterEndpointAsync(ConnectionMultiplexer sentinel)
        {
            var endpoints = sentinel.GetEndPoints().ToArray();
            if (endpoints.Length == 0)
            {
                Log.Error("Sentinel connection içinde endpoint yok.");
                return null;
            }

            foreach (var ep in endpoints)
            {
                try
                {
                    var server = sentinel.GetServer(ep);
                    Log.Info($"Master discovery deneniyor → sentinel:{ep}");

                    if (!server.IsConnected)
                    {
                        Log.Warn($"  Sentinel bağlı değil, atlanıyor: {ep}");
                        continue;
                    }

                    var masterEndpoint = await server.SentinelGetMasterAddressByNameAsync(Config.MasterName);

                    if (masterEndpoint is IPEndPoint ipEndPoint)
                    {
                        Log.Ok($"  Master bilgisi alındı ← {ep}");
                        return ipEndPoint;
                    }

                    Log.Warn($"  Geçersiz master endpoint döndü: {masterEndpoint}");
                }
                catch (Exception ex)
                {
                    Log.Warn($"  Sentinel {ep} sorgusunda hata: {ex.Message}");
                }
            }

            return null;
        }

        static async Task RunReadWriteTest(IConnectionMultiplexer conn)
        {
            var db = conn.GetDatabase(Config.Database);
            Log.Info($"Kullanılan DB: {Config.Database}");

            Log.Info("PING gönderiliyor...");
            var sw = Stopwatch.StartNew();
            var latency = await db.PingAsync();
            sw.Stop();
            Log.Ok($"PING yanıtı: {latency.TotalMilliseconds:F2} ms");

            var writtenKeys = new List<string>();
            Log.Info($"{Config.WriteCount} adet key yazılıyor (prefix: {Config.TestKeyPrefix})...");
            var failures = 0;

            for (int i = 1; i <= Config.WriteCount; i++)
            {
                var key = $"{Config.TestKeyPrefix}{Guid.NewGuid():N}";
                var value = $"test-value-{i}-{DateTime.UtcNow:O}";
                var ttl = TimeSpan.FromSeconds(Config.TtlSeconds);

                sw.Restart();

                try
                {
                    var ok = await db.StringSetAsync(key, value, ttl);
                    sw.Stop();

                    if (ok)
                    {
                        writtenKeys.Add(key);
                        Log.Ok($"  [W{i:D2}] SET {key[^12..]}…  ({sw.ElapsedMilliseconds} ms)  TTL:{Config.TtlSeconds}s");
                    }
                    else
                    {
                        Log.Warn($"  [W{i:D2}] SET başarısız (false döndü): {key}");
                        failures++;
                    }
                }
                catch (Exception ex)
                {
                    Log.Error($"  [W{i:D2}] SET hatası: {ex.Message}");
                    failures++;
                }
            }

            Log.Info($"Yazma özeti: {writtenKeys.Count} başarılı, {failures} hatalı");

            Log.Info($"{Math.Min(Config.ReadCount, writtenKeys.Count)} key okunuyor...");
            var readKeys = writtenKeys.Take(Config.ReadCount).ToList();
            var readOk = 0;
            var readFail = 0;

            foreach (var key in readKeys)
            {
                sw.Restart();

                try
                {
                    var val = await db.StringGetAsync(key);
                    var ttlRemaining = await db.KeyTimeToLiveAsync(key);
                    sw.Stop();

                    if (val.HasValue)
                    {
                        readOk++;
                        Log.Ok($"  [R]  GET {key[^12..]}…  değer uzunluğu:{((string?)val)?.Length}  TTL kalan:{ttlRemaining?.TotalSeconds:F0}s  ({sw.ElapsedMilliseconds} ms)");
                    }
                    else
                    {
                        Log.Warn($"  [R]  GET {key} → boş değer (key yok?)");
                        readFail++;
                    }
                }
                catch (Exception ex)
                {
                    Log.Error($"  [R]  GET hatası: {ex.Message}");
                    readFail++;
                }
            }

            Log.Info($"Okuma özeti: {readOk} başarılı, {readFail} hatalı");

            Log.Info("Test key'leri siliniyor...");
            var deleted = 0;
            foreach (var key in writtenKeys)
            {
                try
                {
                    if (await db.KeyDeleteAsync(key))
                        deleted++;
                }
                catch
                {
                }
            }

            Log.Ok($"{deleted}/{writtenKeys.Count} key silindi.");
            PrintSummary(writtenKeys.Count, failures, readOk, readFail, deleted);
        }

        static ConfigurationOptions BuildSingleOptions(string? host = null, int? port = null)
        {
            var actualHost = host ?? Config.UatHost;
            var actualPort = port ?? Config.UatPort;

            var opts = new ConfigurationOptions
            {
                User = Config.AclUsername,
                Password = Config.AclPassword,
                ConnectTimeout = Config.ConnectTimeout,
                SyncTimeout = Config.SyncTimeout,
                AsyncTimeout = Config.AsyncTimeout,
                AbortOnConnectFail = false,
                AllowAdmin = true,
                DefaultDatabase = Config.Database
            };

            opts.EndPoints.Add(actualHost, actualPort);
            return opts;
        }

        static void AttachConnectionEvents(ConnectionMultiplexer conn, string name)
        {
            conn.ConnectionFailed += (_, e) =>
            {
                Log.Warn($"{name} ConnectionFailed → {e.EndPoint}  FailureType:{e.FailureType}  Exception:{e.Exception?.Message}");
            };

            conn.ConnectionRestored += (_, e) =>
            {
                Log.Ok($"{name} ConnectionRestored → {e.EndPoint}  FailureType:{e.FailureType}");
            };

            conn.InternalError += (_, e) =>
            {
                Log.Warn($"{name} InternalError → {e.Exception?.Message}");
            };

            conn.ErrorMessage += (_, e) =>
            {
                Log.Warn($"{name} ErrorMessage → {e.Message}");
            };

            conn.ConfigurationChanged += (_, e) =>
            {
                Log.Info($"{name} ConfigurationChanged → {e.EndPoint}");
            };

            conn.HashSlotMoved += (_, e) =>
            {
                Log.Info($"{name} HashSlotMoved → Old:{e.OldEndPoint} New:{e.NewEndPoint}");
            };
        }

        static void PrintServerInfo(IConnectionMultiplexer conn, string host, int port)
        {
            try
            {
                var server = conn.GetServer(host, port);
                var info = server.Info("server");
                var flat = info.SelectMany(g => g).ToList();

                var redisVersion = flat.FirstOrDefault(x => x.Key == "redis_version").Value ?? "?";
                var role = flat.FirstOrDefault(x => x.Key == "role").Value ?? "?";
                var usedMem = flat.FirstOrDefault(x => x.Key == "used_memory_human").Value ?? "?";

                Log.Info($"Sunucu bilgisi → Redis v{redisVersion}  rol:{role}  bellek:{usedMem}");
            }
            catch (Exception ex)
            {
                Log.Warn($"Sunucu bilgisi alınamadı: {ex.Message}");
            }
        }

        static void PrintSummary(int written, int writeFail, int readOk, int readFail, int deleted)
        {
            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine("  ┌─────────────────────────────────────┐");
            Console.WriteLine("  │          TEST SONUÇLARI             │");
            Console.WriteLine("  ├─────────────────────────────────────┤");
            PrintSummaryLine("Yazma Başarılı", written.ToString(), ConsoleColor.Green);
            PrintSummaryLine("Yazma Hatalı", writeFail.ToString(), writeFail > 0 ? ConsoleColor.Red : ConsoleColor.Green);
            PrintSummaryLine("Okuma Başarılı", readOk.ToString(), ConsoleColor.Green);
            PrintSummaryLine("Okuma Hatalı", readFail.ToString(), readFail > 0 ? ConsoleColor.Red : ConsoleColor.Green);
            PrintSummaryLine("Silinen Key", deleted.ToString(), ConsoleColor.Cyan);
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine("  └─────────────────────────────────────┘");
            Console.ResetColor();
        }

        static void PrintSummaryLine(string label, string value, ConsoleColor valueColor)
        {
            Console.ForegroundColor = ConsoleColor.White;
            Console.Write($"  │  {label,-20} ");
            Console.ForegroundColor = valueColor;
            Console.Write($"{value,6}");
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine("               │");
            Console.ResetColor();
        }

        static void PrintBanner()
        {
            Console.Clear();
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine(@"
  ██████╗ ███████╗██████╗ ██╗███████╗    ████████╗███████╗███████╗████████╗
  ██╔══██╗██╔════╝██╔══██╗██║██╔════╝    ╚══██╔══╝██╔════╝██╔════╝╚══██╔══╝
  ██████╔╝█████╗  ██║  ██║██║███████╗       ██║   █████╗  ███████╗   ██║   
  ██╔══██╗██╔══╝  ██║  ██║██║╚════██║       ██║   ██╔══╝  ╚════██║   ██║   
  ██║  ██║███████╗██████╔╝██║███████║       ██║   ███████╗███████║   ██║   
  ╚═╝  ╚═╝╚══════╝╚═════╝ ╚═╝╚══════╝       ╚═╝   ╚══════╝╚══════╝   ╚═╝   
     Sentinel Bağlantı Test Konsolu v1.2 by Polar Bilgisayar Ltd.Şti.
                          www.polarcomputer.com
");
            Console.ResetColor();
        }

        static void PrintConfig()
        {
            Log.Header("  ── AKTİF YAPILANDIRMA ───────────────────────────────────────────");
            Log.Info($"  Kaynak         : {Config.LoadedFrom}");
            Log.Info($"  Ortam          : {Config.Environment}");

            if (Config.Environment.Equals("PROD", StringComparison.OrdinalIgnoreCase))
            {
                Log.Info($"  Sentinel Host  : {string.Join(", ", Config.SentinelHosts)}");
                Log.Info($"  Sentinel Count : {Config.SentinelHosts.Length}");
                Log.Info($"  Sentinel Port  : {Config.SentinelPort}");
                Log.Info($"  Redis Port     : {Config.RedisPort}");
                Log.Info($"  Master Adı     : {Config.MasterName}");
            }
            else
            {
                Log.Info($"  UAT Host       : {Config.UatHost}:{Config.UatPort}");
            }

            Log.Info($"  ACL Kullanıcı  : {Config.AclUsername}");
            Log.Info($"  ACL Şifre      : {"*".PadRight(Config.AclPassword.Length, '*')}");
            Log.Info($"  Database       : {Config.Database}");
            Log.Info($"  Key Prefix     : {Config.TestKeyPrefix}");
            Log.Info($"  Yazma Sayısı   : {Config.WriteCount}");
            Log.Info($"  Okuma Sayısı   : {Config.ReadCount}");
            Log.Info($"  TTL (sn)       : {Config.TtlSeconds}");
            Log.Info($"  Conn Timeout   : {Config.ConnectTimeout} ms");
            Log.Header("  ─────────────────────────────────────────────────────────────────");
            Console.WriteLine();
        }
    }
}