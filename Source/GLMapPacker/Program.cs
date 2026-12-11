using System;
using System.Windows.Forms;

namespace GLMapPacker;

internal static class Program
{
	[STAThread]
	private static void Main()
	{
		Settings.Load();
		Ui.Init(Settings.UiScale);
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(defaultValue: false);
		Theme.ApplySettings();
		Application.Run(new MainForm());
	}
}
