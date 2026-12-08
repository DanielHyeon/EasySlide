using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

public class AlertStateTests
{
    [Fact]
    public void AlertSettingsShowsOneAlertAndStopLiveEndsIt()
    {
        string parental = Gf.Alert.ParentalDetails;
        string message = Gf.Alert.MessageDetails;
        try
        {
            Gf.Alert.ParentalDetails = "Car 12";
            Gf.Alert.MessageDetails = "Welcome";

            Gf.AlertSettings(AlertType.Parental);
            Assert.Equal(Gf.ParentalAlert.Heading.Trim() + " Car 12", Gf.Alert.Text);
            Assert.Equal(Gf.ParentalAlert.Duration, Gf.Alert.TimeRemaining);
            Assert.True(Gf.Alert.ParentalLive);
            Assert.False(Gf.Alert.MessageLive);

            Gf.AlertSettings(AlertType.Message); // replaces the parental alert
            Assert.Equal("Welcome", Gf.Alert.Text);
            Assert.False(Gf.Alert.ParentalLive);
            Assert.True(Gf.Alert.MessageLive);

            Gf.Alert.StopLive();
            Assert.False(Gf.Alert.ParentalLive);
            Assert.False(Gf.Alert.MessageLive);
        }
        finally
        {
            Gf.Alert.ParentalDetails = parental;
            Gf.Alert.MessageDetails = message;
            Gf.Alert.StopLive();
        }
    }
}
