using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Core
{
    public class CompatibilityEngine : MonoBehaviour
    {
        private static CompatibilityEngine _instance;
        public static CompatibilityEngine Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<CompatibilityEngine>();
                    if (_instance == null)
                    {
                        var go = new GameObject("CompatibilityEngine");
                        _instance = go.AddComponent<CompatibilityEngine>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        // Known socket definitions for Motherboards and CPUs
        private static readonly Dictionary<string, string> KnownSockets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Motherboards
            { "MSI B450 TOMAHAWK MAX", "AM4" },
            { "ASUS ROG STRIX B550-A", "AM4" },
            { "ASUS ROG STRIX B550-A GAMING", "AM4" },
            { "ASUS ROG STRIX X570-E", "AM4" },
            { "ASUS ROG STRIX X570-E GAMING", "AM4" },
            { "ASUS ROG STRIX Z490-E", "LGA 1200" },
            { "ASUS ROG STRIX Z490-E GAMING", "LGA 1200" },
            { "ASUS ROG MAXIMUS IX FORMULA", "LGA 1151" },
            { "ASUS TUF GAMING B660M-PLUS", "LGA 1700" },
            { "ASUS TUF GAMING B660M-PLUS WIFI D4", "LGA 1700" },
            { "NZXT N7 Z490", "LGA 1200" },

            // CPUs
            { "AMD Ryzen 5 5600X", "AM4" },
            { "AMD Ryzen 5 5600X AM4 (PGA 1331)", "AM4" },
            { "AMD Ryzen 5 7600", "AM5" },
            { "AMD Ryzen 5 7600 AM5", "AM5" },
            { "AMD Ryzen 7000 Series", "AM5" },
            { "AMD LGA1700 RYZEN 7000", "AM5" },
            { "Intel 9th Gen Core i9", "LGA 1151" },
            { "Intel Core i5-661", "LGA 1156" },
            { "Intel Celeron G1610", "LGA 1155" },
            { "Intel Celeron G1610 LGA 1155", "LGA 1155" }
        };

        // Known wattage ratings
        private static readonly Dictionary<string, int> KnownWattages = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            // GPUs
            { "GeForce RTX 3080 Gaming", 320 },
            { "Rtx 3080", 320 },
            { "GeForce RTX 3060 Ti", 200 },
            { "RTX_3060Ti", 200 },
            { "Radeon RX 580 Gaming", 185 },
            { "AMD RX 580", 185 },
            { "Radeon RX Vega 64", 295 },
            { "Radeon RX Vega", 295 },
            { "GeForce GTX 750 Ti", 60 },
            { "GTX 750 ti", 60 },
            { "Radeon R7 Series", 30 },
            { "R7 Amd", 30 },

            // CPUs
            { "AMD Ryzen 5 5600X", 65 },
            { "AMD Ryzen 5 7600", 65 },
            { "AMD Ryzen 7000 Series", 105 },
            { "AMD LGA1700 RYZEN 7000", 105 },
            { "Intel 9th Gen Core i9", 95 },
            { "Intel Core i5-661", 87 },
            { "Intel Celeron G1610", 55 },

            // PSUs
            { "PSU 500W Standard", 500 },
            { "PSU 500watt", 500 },
            { "PSU 1000W Modular", 1000 },
            { "PSU 1000W", 1000 }
        };

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        /// <summary>
        /// Validates that the CPU's socket is compatible with the Motherboard's socket.
        /// </summary>
        public static bool ValidateCPUMotherboard(string cpuSocket, string moboSocket)
        {
            if (string.IsNullOrWhiteSpace(cpuSocket) || string.IsNullOrWhiteSpace(moboSocket))
            {
                return false;
            }

            string sCpu = NormalizeSocket(cpuSocket);
            string sMobo = NormalizeSocket(moboSocket);

            if (sCpu == sMobo) return true;

            // Handle dual/multi-socket support syntax (e.g. "AM5 / LGA1700")
            if (sCpu.Contains("/") || sCpu.Contains(","))
            {
                var parts = sCpu.Split(new[] { '/', ',' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var p in parts)
                {
                    if (NormalizeSocket(p) == sMobo) return true;
                }
            }

            if (sMobo.Contains("/") || sMobo.Contains(","))
            {
                var parts = sMobo.Split(new[] { '/', ',' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var p in parts)
                {
                    if (NormalizeSocket(p) == sCpu) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Validates that the power supply wattage can satisfy the total system wattage.
        /// </summary>
        public static bool ValidatePowerSupply(int totalWattage, int psuWattage)
        {
            if (psuWattage <= 0) return false;
            return psuWattage >= totalWattage;
        }

        /// <summary>
        /// Normalizes socket strings into uppercase alphanumeric representations for reliable comparison (e.g. "LGA 1151" -> "LGA1151").
        /// </summary>
        public static string NormalizeSocket(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            return raw.Replace(" ", "").Replace("-", "").ToUpperInvariant();
        }

        /// <summary>
        /// Extracts or determines the socket type from a GameObject, its PartMetadata, or its name hierarchy.
        /// </summary>
        public static string GetSocket(GameObject part)
        {
            if (part == null) return "";

            // 1. Check PartMetadata component
            var meta = part.GetComponent<PartMetadata>();
            if (meta != null && !string.IsNullOrEmpty(meta.socket))
            {
                return meta.socket;
            }

            // 2. Check known socket dictionary by exact or substring match
            string partName = part.name.Trim();
            if (KnownSockets.TryGetValue(partName, out string foundSocket))
            {
                return foundSocket;
            }

            foreach (var kvp in KnownSockets)
            {
                if (partName.IndexOf(kvp.Key, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    kvp.Key.IndexOf(partName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return kvp.Value;
                }
            }

            // 3. Fallback to Regex extraction on part name or child names
            string regexResult = ExtractSocket(partName);
            if (!string.IsNullOrEmpty(regexResult)) return regexResult;

            foreach (Transform child in part.transform)
            {
                regexResult = ExtractSocket(child.name);
                if (!string.IsNullOrEmpty(regexResult)) return regexResult;
            }

            return "Unknown";
        }

        /// <summary>
        /// Extracts or determines the socket type from a part name or spec string.
        /// </summary>
        public static string GetSocket(string partNameOrSpecs)
        {
            if (string.IsNullOrWhiteSpace(partNameOrSpecs)) return "";

            string trimmed = partNameOrSpecs.Trim();
            if (KnownSockets.TryGetValue(trimmed, out string foundSocket))
            {
                return foundSocket;
            }

            foreach (var kvp in KnownSockets)
            {
                if (trimmed.IndexOf(kvp.Key, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    kvp.Key.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return kvp.Value;
                }
            }

            string extracted = ExtractSocket(trimmed);
            if (!string.IsNullOrEmpty(extracted)) return extracted;

            return "Unknown";
        }

        /// <summary>
        /// Extracts socket string using pattern matching for common socket designs (AM4, AM5, LGA 1151, LGA 1200, LGA 1700, etc.).
        /// </summary>
        public static string ExtractSocket(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";

            var matches = Regex.Matches(text, @"\b(AM[45]|LGA\s*\d{3,4})\b", RegexOptions.IgnoreCase);
            if (matches.Count > 1)
            {
                var sockets = new List<string>();
                foreach (Match m in matches)
                {
                    string s = m.Value.Trim();
                    if (!sockets.Contains(s)) sockets.Add(s);
                }
                return string.Join(" / ", sockets);
            }
            else if (matches.Count == 1)
            {
                return matches[0].Value.Trim();
            }

            if (text.IndexOf("AM4", StringComparison.OrdinalIgnoreCase) >= 0) return "AM4";
            if (text.IndexOf("AM5", StringComparison.OrdinalIgnoreCase) >= 0) return "AM5";
            if (text.IndexOf("1151", StringComparison.OrdinalIgnoreCase) >= 0) return "LGA 1151";
            if (text.IndexOf("1155", StringComparison.OrdinalIgnoreCase) >= 0) return "LGA 1155";
            if (text.IndexOf("1156", StringComparison.OrdinalIgnoreCase) >= 0) return "LGA 1156";
            if (text.IndexOf("1200", StringComparison.OrdinalIgnoreCase) >= 0) return "LGA 1200";
            if (text.IndexOf("1700", StringComparison.OrdinalIgnoreCase) >= 0) return "LGA 1700";

            return "";
        }

        /// <summary>
        /// Gets the rated wattage for a part, either from PartMetadata or known parts dictionary.
        /// </summary>
        public static int GetWattage(GameObject part)
        {
            if (part == null) return 0;

            var meta = part.GetComponent<PartMetadata>();
            if (meta != null && meta.wattage > 0) return meta.wattage;

            string partName = part.name.Trim();
            if (KnownWattages.TryGetValue(partName, out int w)) return w;

            foreach (var kvp in KnownWattages)
            {
                if (partName.IndexOf(kvp.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return kvp.Value;
                }
            }

            return ExtractWattage(partName);
        }

        /// <summary>
        /// Extracts wattage number from strings such as "65W TDP" or "1000 Watt".
        /// </summary>
        public static int ExtractWattage(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var match = Regex.Match(text, @"(\d+)\s*(W|Watt)", RegexOptions.IgnoreCase);
            if (match.Success && int.TryParse(match.Groups[1].Value, out int w))
            {
                return w;
            }
            return 0;
        }

        /// <summary>
        /// Resolves clean display name for notifications.
        /// </summary>
        public static string GetPartDisplayName(GameObject part)
        {
            if (part == null) return "Unknown Part";

            var meta = part.GetComponent<PartMetadata>();
            if (meta != null && !string.IsNullOrEmpty(meta.partName))
            {
                return meta.partName;
            }

            string clean = part.name.Replace("(Clone)", "").Trim();
            return clean;
        }
    }
}
