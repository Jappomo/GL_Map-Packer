using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GLMapPacker;

internal static class Program
{
	[DllImport("kernel32.dll")]
	private static extern bool AttachConsole(int processId);

	private const int AttachParentProcess = -1;

	[STAThread]
	private static int Main(string[] args)
	{
		Settings.Load();

		// With a command argument the same exe runs headless (for scripts and AI agents); with none it
		// opens the GUI. See Cli.cs for the commands.
		if (args.Length > 0 && (Cli.IsCommand(args[0]) || args[0] == "help" || args[0] == "--help" || args[0] == "-h"))
		{
			// A WinForms exe has no console of its own on Windows; attach to the launching terminal so the
			// JSON result and any errors are visible. (On other platforms the console is already there.)
			if (Environment.OSVersion.Platform == PlatformID.Win32NT)
			{
				try { AttachConsole(AttachParentProcess); } catch { }
			}
			return Cli.Run(args);
		}

		Ui.Init(Settings.UiScale);
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(defaultValue: false);
		Theme.ApplySettings();
		Application.Run(new MainForm());
		return 0;
	}
}
