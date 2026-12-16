using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Newtonsoft.Json;
using SPT.Common.Http;

namespace ReFenced.Client
{
    /// <summary>Calls to the Re-Fenced server routes. Failures are logged and return null, so vanilla behaviour takes over.</summary>
    internal static class Server
    {
        private static ClientConfig _config;

        public static ClientConfig Config => _config ??= Get<ClientConfig>("/refenced/client-config") ?? new ClientConfig();

        public static T Get<T>(string path)
            where T : class
        {
            try
            {
                return Parse<T>(RequestHandler.GetJson(path));
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Request to {path} failed: {ex.Message}");
                return null;
            }
        }

        public static async Task<T> GetAsync<T>(string path)
            where T : class
        {
            try
            {
                return Parse<T>(await RequestHandler.GetJsonAsync(path));
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Request to {path} failed: {ex.Message}");
                return null;
            }
        }

        /// <summary>The report for the raid or sale that just happened, or null if the server's newest one is older than that.</summary>
        public static RepReport RecentReport(string path, long maxAgeSeconds)
        {
            var response = Get<ReportResponse>(path);
            return response?.Report != null && response.AgeSeconds >= 0 && response.AgeSeconds <= maxAgeSeconds ? response.Report : null;
        }

        private static T Parse<T>(string json)
            where T : class => string.IsNullOrEmpty(json) || json == "null" ? null : JsonConvert.DeserializeObject<T>(json);

        /// <summary>A rep change as Fence's messages show it: two decimals, with a sign.</summary>
        public static string Rep(double value) => value.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture).Replace('-', '−');

        public static string Roubles(double value) => value.ToString("N0", CultureInfo.InvariantCulture);
    }

    internal class ClientConfig
    {
        public double LevelFloorPenaltiesFrom { get; set; } = 6;
    }

    internal class ReportResponse
    {
        public long AgeSeconds { get; set; }
        public RepReport Report { get; set; }
    }

    internal class RepReport
    {
        public long Time { get; set; }
        public double Before { get; set; }
        public double After { get; set; }
        public Dictionary<string, double> Lines { get; set; } = new Dictionary<string, double>();
        public double Roubles { get; set; }
    }

    internal class RerollInfo
    {
        public double Cost { get; set; }
        public long CooldownSeconds { get; set; }
        public double Rep { get; set; }
    }
}
