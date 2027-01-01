using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GLMapPacker;

// Rearranges a container's controls without showing the steps: Windows draws nothing in it until the change
// is done, then the finished picture goes up in one piece. Without it, controls that appear or move paint
// one by one and flicker.
public static class Redraw
{
	private const int WM_SETREDRAW = 0x000B;

	// RDW_INVALIDATE | RDW_ALLCHILDREN | RDW_UPDATENOW
	private const uint RedrawAll = 0x0001 | 0x0080 | 0x0100;

	// DCX_CACHE without DCX_CLIPCHILDREN: draws over the child controls too.
	private const uint OverChildren = 0x0002;

	[DllImport("user32.dll", EntryPoint = "SendMessageW")]
	private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

	[DllImport("user32.dll")]
	private static extern bool RedrawWindow(IntPtr hWnd, IntPtr rect, IntPtr region, uint flags);

	[DllImport("user32.dll")]
	private static extern IntPtr GetDCEx(IntPtr hWnd, IntPtr region, uint flags);

	[DllImport("user32.dll")]
	private static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);

	private const int WM_PRINT = 0x0317;

	// PRF_NONCLIENT | PRF_CLIENT | PRF_ERASEBKGND
	private const int PrintAll = 0x0002 | 0x0004 | 0x0008;

	private const int SRCCOPY = 0x00CC0020;

	[DllImport("gdi32.dll")]
	private static extern IntPtr CreateCompatibleDC(IntPtr dc);

	[DllImport("gdi32.dll")]
	private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);

	[DllImport("gdi32.dll")]
	private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(IntPtr obj);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteDC(IntPtr dc);

	[DllImport("gdi32.dll")]
	private static extern bool BitBlt(IntPtr dc, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, int operation);

	private static readonly HashSet<Control> held = new HashSet<Control>();

	public static void Once(Control c, Action change)
	{
		// A hidden container draws nothing anyway, and turning drawing back on would mark its window as shown.
		if (Environment.OSVersion.Platform != PlatformID.Win32NT || !c.IsHandleCreated || !c.Visible || !held.Add(c))
		{
			change();
			return;
		}
		IntPtr handle = c.Handle;
		SendMessage(handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
		try
		{
			change();
		}
		finally
		{
			held.Remove(c);
			SendMessage(handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
			Present(c);
			// The controls still paint themselves one by one, but over the same picture.
			RedrawWindow(handle, IntPtr.Zero, IntPtr.Zero, RedrawAll);
		}
	}

	private static void Present(Control c)
	{
		if (c.Width <= 0 || c.Height <= 0)
		{
			return;
		}
		IntPtr dc = IntPtr.Zero;
		try
		{
			dc = GetDCEx(c.Handle, IntPtr.Zero, OverChildren);
			if (dc != IntPtr.Zero)
			{
				painter.Draw(c, dc, 0, 0);
			}
		}
		catch (Exception)
		{
			// Only the smoothness is lost; the normal repaint follows.
		}
		finally
		{
			if (dc != IntPtr.Zero)
			{
				ReleaseDC(c.Handle, dc);
			}
		}
	}

	private static readonly Painter painter = new Painter();

	// Draws a control and everything in it off screen, then copies it to the target. Each control gets its own
	// buffer: GDI text ignores an offset or clip set on a shared one. Screen buffers rather than a Bitmap, so
	// text is smoothed exactly as on the screen.
	private sealed class Painter : Control
	{
		public void Draw(Control c, IntPtr target, int x, int y)
		{
			IntPtr dc = CreateCompatibleDC(target);
			if (dc == IntPtr.Zero)
			{
				return;
			}
			IntPtr bitmap = CreateCompatibleBitmap(target, c.Width, c.Height);
			if (bitmap == IntPtr.Zero)
			{
				DeleteDC(dc);
				return;
			}
			IntPtr previous = SelectObject(dc, bitmap);
			try
			{
				// What is behind it, for the parts it leaves open.
				BitBlt(dc, 0, 0, c.Width, c.Height, target, x, y, SRCCOPY);
				if (c is TextBoxBase)
				{
					// Painted by Windows, not by the control.
					SendMessage(c.Handle, WM_PRINT, dc, (IntPtr)PrintAll);
				}
				else
				{
					using (Graphics g = Graphics.FromHdc(dc))
					using (PaintEventArgs e = new PaintEventArgs(g, new Rectangle(Point.Empty, c.Size)))
					{
						InvokePaintBackground(c, e);
						InvokePaint(c, e);
					}
					// Last to first: the first child is on top.
					for (int i = c.Controls.Count - 1; i >= 0; i--)
					{
						Control child = c.Controls[i];
						if (child.Visible && child.Width > 0 && child.Height > 0 && child.Bounds.IntersectsWith(c.ClientRectangle))
						{
							Draw(child, dc, child.Left, child.Top);
						}
					}
				}
				BitBlt(target, x, y, c.Width, c.Height, dc, 0, 0, SRCCOPY);
			}
			finally
			{
				SelectObject(dc, previous);
				DeleteObject(bitmap);
				DeleteDC(dc);
			}
		}
	}

	// A plain panel that paints its background off screen.
	public sealed class BufferedPanel : Panel
	{
		public BufferedPanel()
		{
			DoubleBuffered = true;
		}
	}
}
