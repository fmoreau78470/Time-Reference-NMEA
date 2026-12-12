using System.Management;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace TimeReference.Core.Services;

/// <summary>
/// Vérifie la version du firmware RP2040 connecté.
/// Le firmware publie sa version dans le numéro de série USB (TRN-FW-x.y.z),
/// lisible via WMI même quand le port COM est occupé par ntpd.
/// Un RP2040 est par ailleurs identifiable par son VID USB (2E8A), ce qui
/// permet de distinguer « RP2040 connecté avec ancien firmware » de
/// « aucun RP2040 détecté ».
/// </summary>
[SupportedOSPlatform("windows")]
public class FirmwareVersionService
{
    /// <summary>Version minimale attendue du firmware (TRN-FW-x.y.z).</summary>
    public const string ExpectedMinimumVersion = "1.4.1";

    private const string SerialPrefix = "TRN-FW-";
    private const string Rp2040UsbVid = "VID_2E8A";
    private static readonly Regex SerialVersionRegex =
        new(Regex.Escape(SerialPrefix) + @"(\d+\.\d+\.\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ComPortRegex = new(@"\((COM\d+)\)\s*$", RegexOptions.Compiled);

    /// <summary>Informations relevées sur l'interface RP2040 connectée.</summary>
    public class FirmwareInfo
    {
        /// <summary>True si un RP2040 (VID 2E8A) ou un firmware TRN-FW a été détecté sur les ports COM.</summary>
        public bool Rp2040Detected { get; set; }

        /// <summary>Port COM associé (ex. COM5), ou null si indéterminé.</summary>
        public string? PortName { get; set; }

        /// <summary>Version annoncée par le firmware (ex. 1.4.1), ou null si le firmware
        /// ne la publie pas (firmware antérieur à 1.4.1).</summary>
        public string? Version { get; set; }
    }

    /// <summary>
    /// Recherche l'interface RP2040 parmi les ports COM présents et extrait
    /// la version du firmware depuis le numéro de série USB.
    /// Retourne null si aucun RP2040 n'est détecté, sinon une FirmwareInfo dont
    /// Version vaut null si le firmware ne publie pas sa version.
    /// </summary>
    public FirmwareInfo? GetConnectedFirmware()
    {
        var result = new FirmwareInfo();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DeviceID FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'");

            foreach (var instance in searcher.Get())
            {
                string? deviceId = null;
                string? name = null;
                try
                {
                    deviceId = instance["DeviceID"]?.ToString();
                    name = instance["Name"]?.ToString();
                }
                finally
                {
                    (instance as IDisposable)?.Dispose();
                }

                if (string.IsNullOrEmpty(deviceId)) continue;

                // Le numéro de série USB est le dernier segment du DeviceID :
                // USB\VID_2E8A&PID_000A\TRN-FW-1.4.1
                string serial = deviceId.Substring(deviceId.LastIndexOf('\\') + 1);
                var match = SerialVersionRegex.Match(serial);
                if (match.Success)
                {
                    result.Rp2040Detected = true;
                    result.PortName = ExtractPort(name);
                    result.Version = match.Groups[1].Value;
                    return result;
                }

                // RP2040 avec firmware antérieur : VID Raspberry Pi mais pas de
                // version publiée dans le numéro de série.
                if (deviceId.Contains(Rp2040UsbVid, StringComparison.OrdinalIgnoreCase))
                {
                    result.Rp2040Detected = true;
                    result.PortName ??= ExtractPort(name);
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Warning($"Recherche du firmware via WMI impossible : {ex.Message}");
        }

        return result.Rp2040Detected ? result : null;
    }

    private static string? ExtractPort(string? name)
    {
        if (name is null) return null;
        var m = ComPortRegex.Match(name);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>Indique si la version détectée est inférieure à la version minimale attendue.</summary>
    public static bool IsOutdated(string detectedVersion)
    {
        return Version.TryParse(detectedVersion, out var detected)
            && detected < Version.Parse(ExpectedMinimumVersion);
    }
}
