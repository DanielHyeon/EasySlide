using System;
using System.Drawing;
using System.Windows.Forms;
using Xunit;

namespace Axicultus.Tests;

public class ControlFontTests
{
    [Fact]
    public void SetControlFontDisposesOnlyTheFontItGaveBefore()
    {
        MonitorPresentationTests.RunOnSta(() =>
        {
            using var parentFont = new Font("Microsoft Sans Serif", 9f);
            using var parent = new Panel { Font = parentFont };
            using var label = new Label();
            parent.Controls.Add(label);
            Assert.Same(parentFont, label.Font);

            var first = new Font(label.Font, FontStyle.Bold);
            Gf.SetControlFont(label, first);
            Assert.False(IsDisposed(parentFont)); // the parent's font, shown by the label until then, is not the label's to free

            var second = new Font(label.Font, FontStyle.Regular);
            Gf.SetControlFont(label, second);
            Assert.True(IsDisposed(first));
            Assert.Same(second, label.Font);

            Gf.SetControlFont(label, second);
            Assert.False(IsDisposed(second));
            second.Dispose();
        });
    }

    private static bool IsDisposed(Font font)
    {
        try
        {
            font.GetHeight();
            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }
}
