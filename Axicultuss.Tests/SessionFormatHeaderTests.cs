using System;
using Axicultus.Util;
using Xunit;

namespace Axicultus.Tests;

public class SessionFormatHeaderTests
{
    [Theory]
    [InlineData('>')]
    [InlineData('|')]
    public void LoadingReusesSlotsAndKeepsTheLastValueForKeysOneThrough254(char separator)
    {
        var slots = new string[Gf.HeaderDataMax + 1];
        Array.Fill(slots, "previous");
        const string header = "0=outside>001=old> +1 = 한글 = 값 >2=old>2>" +
                              "3=old>3=>4=x|5=y>255=outside>-1=outside>999999999999=outside>" +
                              "invalid>6=value>>7=first>7=last>254=final";
        var expected = new string[slots.Length];
        Array.Fill(expected, "");
        expected[1] = " 한글 = 값 ";
        expected[4] = "x|5=y";
        expected[6] = "value";
        expected[7] = "last";
        expected[254] = "final";
        expected[255] = "previous";
        Assert.Equal(1, Gf.LoadHeaderData(header, slots, separator));
        Assert.Equal(expected, slots);
    }

    [Theory]
    [InlineData("", -1)]
    [InlineData("[old format]", -1)]
    [InlineData(">", 1)]
    public void ReloadClearsPreviousSessionEvenWhenHeaderIsEmptyOrLegacy(string header, int result)
    {
        var slots = new string[Gf.HeaderDataMax];
        Gf.LoadHeaderData("1=320>254=last", slots, '>');
        Assert.Equal(result, Gf.LoadHeaderData(header, slots, '>'));
        Assert.All(slots, value => Assert.Equal("", value));
    }

    [Fact]
    public void LegacyConversionPreservesMetadataDuplicatesAndValuesContainingEquals()
    {
        string title = "old", folder = "keep", rotate = "old";
        string header = "[\u0001=320*\u0002old=a=[b]*\u0002*=\u0002*n=one*n=제[목]*\u001f=]";
        Assert.Equal(320, DataUtil.Convertv32FormatString(ref header, '*', ref title, ref folder, ref rotate));
        Assert.Equal("11=a=b>11=>", header);
        Assert.Equal(("제목", "keep", ""), (title, folder, rotate));
    }

    [Fact]
    public void Legacy32ImportReadsTheConvertedHeaderBeforeTheFirstSong()
    {
        const string file = "[\u0001=320|\u0002=old|\u0002=last|\u0003=kept=whole]\nfirst song";
        var slots = new string[Gf.HeaderDataMax];
        Assert.Equal(file.IndexOf(']'), Gf.Load32HeaderData("", file, slots, '|'));
        Assert.Equal("last", slots[11]);
        Assert.Equal("kept=whole", slots[12]);
    }

    // a123: Axicultus writes no media default that nobody set. Such a list is read as one with the values AppendTo writes then.
    [Fact]
    public void AHeaderWithoutMediaFieldsIsReadAsTheDefaults()
    {
        var format = new ListDefaultFormat();
        (int, string, int, int, int, int, int, int, string) Media(string header)
        {
            var slots = new string[Gf.HeaderDataMax];
            Gf.LoadHeaderData(header, slots, '>');
            format.Read(slots);
            return (format.MediaOption, format.MediaLocation, format.MediaVolume, format.MediaBalance, format.MediaMute,
                format.MediaRepeat, format.MediaWidescreen, format.MediaCaptureDeviceNumber, format.MediaOutputMonitorName);
        }
        var folder = Gf.Folders[0]; // (Read also sets the default folder's look, which other tests share)
        var saved = (folder.FontAlign[0], folder.FontAlign[1], folder.LeftMargin, folder.RightMargin, folder.BottomMargin);
        try
        {
            Assert.Equal((3, "a.mp4", 70, -20, 1, 1, 1, 2, "Side"), Media("50=3>51=a.mp4>52=70>53=-20>54=7>55=2>56=Side>"));

            var defaults = Media("50=0>51=>52=50>53=0>54=0>55=1>56=>");

            Assert.Equal((0, "", 50, 0, 0, 0, 0, 1, ""), defaults);
            Assert.Equal(defaults, Media("21=1>"));
            Assert.Equal(defaults, Media("51=>55=1>56=>")); // (what Axicultus writes for "no default media")
            Assert.Equal(-1, Media("53=-1>").Item4);
        }
        finally
        {
            (folder.FontAlign[0], folder.FontAlign[1], folder.LeftMargin, folder.RightMargin, folder.BottomMargin) = saved;
        }
    }
}
