using System.Management;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace TimeReference.Core.Services;

/// <summary>
/// Vérifie la version du firmware RP2040 connecté.
/// Le firmware publie sa version dans le numéro de série USB (TRN-FW-x.y.z).
/// Pour un périphérique composite (le RP2040 expose deux CDC : ntpd + télémétrie),
/// ce numéro figure dans le DeviceID du périphérique USB parent
/// (USB\VID_2E8A&PID_xxxx\TRN-FW-x.y.z) et non dans celui des interfaces COM
/// (USB\VID_2E8A&PID_xxxx&MI_00\6&2E4BDB95...). Les deux sont donc analysés.
/// </summary>
[SupportedOSPlatform("windows")]
public class FirmwareVersionService
{
    /// <summary>Version minimale attendue du firmware (TRN-FW-x.y.z).</summary>
    public const string ExpectedMinimumVersion = "1.4.2";

    private const string SerialPrefix = "TRN-FW-";
    private const string Rp2040UsbVid = "VID_2E8A";
    private static readonly Regex SerialVersionRegex =
        new(Regex.Escape(SerialPrefix) + @"(\d+\.\d+\.\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ComPortRegex = new(@"\((COM\d+)\)\s*$", RegexOptions.Compiled);

    /// <summary>Informations relevées sur l'interface RP2040 connectée.</summary>
    public class FirmwareInfo
    {
        /// <summary>True si un RP2040 (VID 2E8A) ou un firmware TRN-FW a été détecté.</summary>
        public bool Rp2040Detected { get; set; }

        /// <summary>Port COM associé (ex. COM5), ou null si indéterminé.</summary>
        public string? PortName { get; set; }

        /// <summary>Version annoncée par le firmware (ex. 1.4.2), ou null si le firmware
        /// ne la publie pas (firmware antérieur à 1.4.2).</summary>
        public string? Version { get; set; }
    }

    /// <summary>
    /// Recherche l'interface RP2040 parmi les périphériques USB/PnP et extrait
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
                "SELECT Name, DeviceID FROM Win32_PnPEntity");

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

                if (string.IsNullOrEmpty(deviceId) ||
                    !deviceId.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase)) continue;

                bool isRp2040 = deviceId.Contains(Rp2040UsbVid, StringComparison.OrdinalIgnoreCase);
                string serial = deviceId.Substring(deviceId.LastIndexOf('\\') + 1);
                var versionMatch = SerialVersionRegex.Match(serial);

                // Interface fille (CDC, HID...) : USB\VID_2E8A&PID_xxxx&MI_00\6&2E4BDB95&0&0000
                if (deviceId.Contains("&MI_", StringComparison.OrdinalIgnoreCase))
                {
                    if (isRp2040)
                    {
                        result.Rp2040Detected = true;
                        if (result.PortName == null)
                        {
                            var port = ComPortRegex.Match(name ?? string.Empty);
                            if (port.Success) result.PortName = port.Groups[1].Value;
                        }
                    }

                    // Cas d'un périphérique CDC simple (non composite) : le numéro
                    // de série publié est bien le dernier segment du DeviceID.
                    if (versionMatch.Success && result.Version == null)
                    {
                        result.Rp2040Detected = true;
                        result.Version = versionMatch.Groups[1].Value;
                    }

                    continue;
                }

                // Périphérique parent (composite) : USB\VID_2E8A&PID_xxxx\<numéro de série>
                if (isRp2040)
                {
                    result.Rp2040Detected = true;
                    if (versionMatch.Success && result.Version == null)
                        result.Version = versionMatch.Groups[1].Value;
                }
                else if (versionMatch.Success)
                {
                    // Firmware TRN-FW sur un périphérique non-RP2040 (VID personnalisé)
                    result.Rp2040Detected = true;
                    if (result.Version == null) result.Version = versionMatch.Groups[1].Value;
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Warning($"Recherche du firmware via WMI impossible : {ex.Message}");
        }

        return result.Rp2040Detected ? result : null;
    }

    /// <summary>Indique si la version détectée est inférieure à la version minimale attendue.</summary>
    public static bool IsOutdated(string detectedVersion)
    {
        return Version.TryParse(detectedVersion, out var detected)
            && detected < Version.Parse(ExpectedMinimumVersion);
    }
}
