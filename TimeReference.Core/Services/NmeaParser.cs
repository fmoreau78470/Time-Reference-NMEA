using System;
using System.Globalization;
using TimeReference.Core.Models;

namespace TimeReference.Core.Services;

public class NmeaParser
{
    /// <summary>
    /// Analyse une phrase NMEA brute et retourne un objet GpsData.
    /// </summary>
    public GpsData Parse(string rawNmea)
    {
        var data = new GpsData { RawNmea = rawNmea };

        if (string.IsNullOrWhiteSpace(rawNmea) || !rawNmea.StartsWith("$"))
        {
            return data;
        }

        var cleanLine = rawNmea.Trim();

        // Une trame NMEA valide possède toujours un checksum : on rejette
        // toute trame corrompue (bruit série) avant de l'utiliser.
        if (!HasValidChecksum(cleanLine))
        {
            return data;
        }

        // On enlève le checksum (*XX)
        if (cleanLine.Contains("*"))
        {
            cleanLine = cleanLine.Split('*')[0];
        }

        var parts = cleanLine.Split(',');

        // Toutes les variantes de talker : $GPRMC, $GNRMC, $GLRMC, $GARMC, $BDRMC...
        if (parts[0].EndsWith("RMC", StringComparison.Ordinal))
        {
            ParseRmc(parts, data);
        }

        return data;
    }

    /// <summary>
    /// Vérifie le checksum NMEA : XOR de tous les caractères entre '$' et '*',
    /// comparé aux deux chiffres hexadécimaux qui suivent l'astérisque.
    /// </summary>
    private static bool HasValidChecksum(string sentence)
    {
        int starIndex = sentence.IndexOf('*');
        if (starIndex < 2 || starIndex + 3 > sentence.Length)
        {
            return false;
        }

        if (!int.TryParse(sentence.Substring(starIndex + 1, 2), NumberStyles.HexNumber,
            CultureInfo.InvariantCulture, out int expected))
        {
            return false;
        }

        int computed = 0;
        for (int i = 1; i < starIndex; i++)
        {
            computed ^= sentence[i];
        }

        return computed == expected;
    }

    private void ParseRmc(string[] parts, GpsData data)
    {
        // Format attendu (min 10 champs): 
        // Index: 0      1         2 3       4 5        6 7   8   9
        //        $GPRMC,HHMMSS.ss,A,llll.ll,a,yyyyy.yy,a,x.x,x.x,ddmmyy,...

        if (parts.Length < 10) return;

        // 1. Validité : A = Active (Valid), V = Void (Invalid)
        data.IsValid = (parts[2] == "A");

        // 2. Heure et Date
        string timeStr = parts[1]; // HHMMSS.ss
        string dateStr = parts[9]; // DDMMYY

        if (timeStr.Length >= 6 && dateStr.Length == 6)
        {
            string dateTimeStr = dateStr + timeStr.Substring(0, 6);

            // AssumeUniversal + AdjustToUniversal : la trame est en UTC et le
            // résultat doit rester en UTC (Kind = Utc), sans conversion locale.
            if (DateTime.TryParseExact(dateTimeStr, "ddMMyyHHmmss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime dt))
            {
                // Fraction de seconde éventuelle (HHMMSS.ss / .sss)
                int dotIndex = timeStr.IndexOf('.');
                if (dotIndex > 0 && dotIndex + 1 < timeStr.Length)
                {
                    string frac = timeStr.Substring(dotIndex + 1);
                    if (double.TryParse("0." + frac, NumberStyles.Any, CultureInfo.InvariantCulture, out double fracSec))
                    {
                        dt = dt.AddMilliseconds(fracSec * 1000);
                    }
                }

                data.UtcTime = dt;
            }
        }

        // Si invalide, on s'arrête souvent ici, mais on a au moins l'heure.
        if (!data.IsValid) return;

        // 3. Latitude (Format NMEA: DDMM.MMMM)
        if (double.TryParse(parts[3], NumberStyles.Any, CultureInfo.InvariantCulture, out double latRaw))
        {
            data.Latitude = NmeaToDecimal(latRaw, parts[4]);
        }

        // 4. Longitude (Format NMEA: DDDMM.MMMM)
        if (double.TryParse(parts[5], NumberStyles.Any, CultureInfo.InvariantCulture, out double lonRaw))
        {
            data.Longitude = NmeaToDecimal(lonRaw, parts[6]);
        }
    }

    /// <summary>
    /// Convertit le format NMEA (DDMM.MMMM) en degrés décimaux classiques.
    /// </summary>
    private double NmeaToDecimal(double nmeaPos, string quadrant)
    {
        double degrees = Math.Floor(nmeaPos / 100);
        double minutes = nmeaPos - (degrees * 100);
        double decimalDegrees = degrees + (minutes / 60);

        if (quadrant == "S" || quadrant == "W")
        {
            decimalDegrees *= -1;
        }

        return decimalDegrees;
    }
}
