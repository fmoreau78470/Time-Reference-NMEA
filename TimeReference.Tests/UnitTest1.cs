using System;
using System.Globalization;
using TimeReference.Core.Services;
using Xunit;

namespace TimeReference.Tests;

public class NmeaParserTests
{
    private static string WithChecksum(string bodyWithoutDollar)
    {
        int sum = 0;
        foreach (char c in bodyWithoutDollar) sum ^= c;
        return $"${bodyWithoutDollar}*{sum:X2}";
    }

    [Fact]
    public void Parse_ValidGprmc_ReturnsUtcTime()
    {
        var parser = new NmeaParser();
        var sentence = WithChecksum("GPRMC,123519,A,4807.038,N,01131.000,E,054.7,054.7,230394,003.3,W");

        var data = parser.Parse(sentence);

        Assert.True(data.IsValid);
        Assert.Equal(new DateTime(1994, 3, 23, 12, 35, 19, DateTimeKind.Utc), data.UtcTime);
        Assert.Equal(DateTimeKind.Utc, data.UtcTime.Kind);
        Assert.Equal(48.1173, data.Latitude, 4);
        Assert.Equal(11.5167, data.Longitude, 4);
    }

    [Fact]
    public void Parse_ValidGnrmc_IsAccepted()
    {
        var parser = new NmeaParser();
        var sentence = WithChecksum("GNRMC,101011.00,A,4850.0000,N,00220.0000,E,0.5,0.0,010225,,,A");

        var data = parser.Parse(sentence);

        Assert.True(data.IsValid);
        Assert.Equal(new DateTime(2025, 2, 1, 10, 10, 11, DateTimeKind.Utc), data.UtcTime);
    }

    [Fact]
    public void Parse_FractionalSeconds_ArePreserved()
    {
        var parser = new NmeaParser();
        var sentence = WithChecksum("GPRMC,123519.50,A,4807.038,N,01131.000,E,054.7,054.7,230394,003.3,W");

        var data = parser.Parse(sentence);

        Assert.Equal(500, data.UtcTime.Millisecond);
    }

    [Fact]
    public void Parse_BadChecksum_IsRejected()
    {
        var parser = new NmeaParser();
        // Checksum volontairement faux
        var sentence = "$GPRMC,123519,A,4807.038,N,01131.000,E,054.7,054.7,230394,003.3,W*00";

        var data = parser.Parse(sentence);

        Assert.Equal(DateTime.MinValue, data.UtcTime);
        Assert.False(data.IsValid);
    }

    [Fact]
    public void Parse_MissingChecksum_IsRejected()
    {
        var parser = new NmeaParser();
        var sentence = "$GPRMC,123519,A,4807.038,N,01131.000,E,054.7,054.7,230394,003.3,W";

        var data = parser.Parse(sentence);

        Assert.Equal(DateTime.MinValue, data.UtcTime);
    }

    [Fact]
    public void Parse_VoidStatus_IsNotValid()
    {
        var parser = new NmeaParser();
        var sentence = WithChecksum("GPRMC,123519,V,4807.038,N,01131.000,E,054.7,054.7,230394,003.3,W");

        var data = parser.Parse(sentence);

        Assert.False(data.IsValid);
        // L'heure reste décodable même sans fix
        Assert.Equal(new DateTime(1994, 3, 23, 12, 35, 19, DateTimeKind.Utc), data.UtcTime);
    }

    [Fact]
    public void Parse_GlrmcTalker_IsAccepted()
    {
        var parser = new NmeaParser();
        var sentence = WithChecksum("GLRMC,101011.00,A,4850.0000,N,00220.0000,E,0.5,0.0,010225,,,A");

        var data = parser.Parse(sentence);

        Assert.True(data.IsValid);
        Assert.Equal(new DateTime(2025, 2, 1, 10, 10, 11, DateTimeKind.Utc), data.UtcTime);
    }
}
