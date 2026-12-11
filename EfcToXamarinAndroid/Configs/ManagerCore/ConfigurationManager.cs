using Newtonsoft.Json;
using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace EfcToXamarinAndroid.Core.Configs.ManagerCore
{
    public sealed class ConfigurationManager
    {
        private static volatile ConfigurationManager? _instance;
        private static readonly object _instanceLock = new object();

        public static event EventHandler ConfigurationManagerChanged;

        /// <summary>
        /// Lazy singleton without exception poisoning: a failed construction
        /// is retried on the next access instead of caching the exception.
        /// </summary>
        public static ConfigurationManager ConfigManager
        {
            get
            {
                if (_instance == null)
                {
                    lock (_instanceLock)
                    {
                        _instance ??= new ConfigurationManager();
                    }
                }
                return _instance;
            }
        }

        private readonly string localFileName;
        public AppConfiguration BankConfigurationFromJson { get; set; }

        private ConfigurationManager()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Personal), "ConfigBank.json"))
        {
        }

        /// <summary>Path-injectable ctor for tests (I2).</summary>
        public ConfigurationManager(string localFilePath)
        {
            localFileName = localFilePath;
            BankConfigurationFromJson = Read();
        }

        private string BackupPath => localFileName + ".bak";
        private string TempPath => localFileName + ".tmp";

        private static AppConfiguration LoadEmbeddedDefaults()
        {
            var assembly = Assembly.GetExecutingAssembly();
            const string resourceName = "EfcToXamarinAndroid.Core.Configs.ConfigBank.json";
            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream == null) return new AppConfiguration();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var json = reader.ReadToEnd();
            return JsonConvert.DeserializeObject<AppConfiguration>(json) ?? new AppConfiguration();
        }

        private static AppConfiguration? TryLoadFrom(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return null;
                return JsonConvert.DeserializeObject<AppConfiguration>(json);
            }
            catch
            {
                return null;
            }
        }

        private AppConfiguration Read()
        {
            // Fallback chain (W2-14): primary → .bak → embedded defaults.
            var existed = File.Exists(localFileName) || File.Exists(BackupPath);
            var configs = TryLoadFrom(localFileName)
                          ?? TryLoadFrom(BackupPath)
                          ?? LoadEmbeddedDefaults();

            EnsureMigrations(configs);
            if (!existed)
            {
                Write(configs);
            }
            return configs;
        }

        private void EnsureMigrations(AppConfiguration configs)
        {
            var needsSave = false;
            if (configs.ReceiptConfigurations == null)
            {
                configs.ReceiptConfigurations = new System.Collections.Generic.List<ReceiptConfiguration>();
                needsSave = true;
            }

            if (!configs.ReceiptConfigurations.Exists(c => c.Name == "Belarus (ch.info-center.by)"))
            {
                try
                {
                    var resourceConfigs = LoadEmbeddedDefaults();
                    var defaultConfig = resourceConfigs.ReceiptConfigurations?
                        .Find(c => c.Name == "Belarus (ch.info-center.by)");
                    if (defaultConfig != null)
                    {
                        configs.ReceiptConfigurations.Insert(0, defaultConfig);
                        needsSave = true;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error migrating config: {ex.Message}");
                }
            }

            if (needsSave)
            {
                Write(configs);
            }
        }

        /// <summary>
        /// Atomic write (W2-14): serialize to a temp file, then atomically
        /// replace the primary (keeping the previous primary as .bak).
        /// A kill mid-write can never corrupt the primary.
        /// </summary>
        private void Write(AppConfiguration appConfiguration)
        {
            var serializer = new JsonSerializer();
            var directory = Path.GetDirectoryName(localFileName);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            var json = JsonConvert.SerializeObject(appConfiguration, Formatting.Indented);
            File.WriteAllText(TempPath, json, Encoding.UTF8);

            try
            {
                if (File.Exists(localFileName))
                    File.Replace(TempPath, localFileName, BackupPath);
                else
                    File.Move(TempPath, localFileName);
            }
            catch
            {
                try { if (File.Exists(TempPath)) File.Delete(TempPath); } catch { }
                throw;
            }
        }

        public void Save()
        {
            lock (_instanceLock)
            {
                Write(BankConfigurationFromJson);
            }
            ConfigurationManagerChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Resets to embedded defaults IN PLACE (W2-14): the AppConfiguration
        /// object identity is preserved so references captured by services
        /// observe the new values.
        /// </summary>
        public void ResetToDefault()
        {
            var fresh = LoadEmbeddedDefaults();
            CopyInto(BankConfigurationFromJson, fresh);
            Write(BankConfigurationFromJson);
            ConfigurationManagerChanged?.Invoke(this, EventArgs.Empty);
        }

        private static void CopyInto(AppConfiguration target, AppConfiguration source)
        {
            target.Banks = source.Banks;
            target.DefaultPeriod = source.DefaultPeriod;
            target.EmailSettings = source.EmailSettings;
            target.ReceiptConfigurations = source.ReceiptConfigurations;
            target.Diagnostics = source.Diagnostics;
        }
    }
}
