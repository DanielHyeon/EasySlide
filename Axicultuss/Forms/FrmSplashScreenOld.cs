using Axicultus.Localization;
using Axicultus.Util;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace Axicultus
{
	public partial class FrmSplashScreenOld : Form
	{

		private static Thread _splashLauncher;

		private static FrmSplashScreenOld _splashScreen;

		public FrmSplashScreenOld()
		{
			Cursor = Cursors.AppStarting;
			InitializeComponent();
			UiText.ApplyTo(this);
			//base.Width = 466;
			//base.Height = 330;
			labelVersion.Text = UiText.Format(nameof(FrmSplashScreenOld), "Version", "5.0.0");
			labelCopyright.Text = '©' + " 2019 daniel park revision";
			labelUser.Text = DataUtil.Trim(RegUtil.GetRegValue("config", "RegistrationUser", ""));
			base.TopMost = false;
		}

		public static void ShowSplash()
		{
			_splashLauncher = new Thread(LaunchSplash);
			_splashLauncher.IsBackground = true;
			_splashLauncher.Start();
		}

		private static void LaunchSplash()
		{
			_splashScreen = new FrmSplashScreenOld();
			Application.Run(_splashScreen);
		}

		private static void CloseSplashDown()
		{
			Application.ExitThread();
		}

		public static void CloseSplash()
		{
			MethodInvoker method = CloseSplashDown;
			_splashScreen.Invoke(method);
		}

		private void TimerCheckClose_Tick(object sender, EventArgs e)
		{
			if (Gf.Startup.SplashBack)
			{
				SplashBack(Min: true);
			}
			if (Gf.Startup.SplashFront)
			{
				SplashBack(Min: false);
			}
			if (Gf.Startup.SplashCanClose)
			{
				CloseSplash();
			}
		}

		private void SplashBack(bool Min)
		{
			if (Min)
			{
				SendToBack();
			}
			else
			{
				BringToFront();
			}
			Gf.Startup.SplashBack = false;
			Gf.Startup.SplashFront = false;
		}

        private void FrmSplashScreen_Load(object sender, EventArgs e)
        {

        }

        private void panel1_Paint(object sender, PaintEventArgs e)
        {

        }
    }
}
