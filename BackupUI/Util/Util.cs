using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SecureServerBackup.Util
{
	public static class Util
	{
		public static void CenterForm(Form form, Form? owner = null)
		{
			if (form == null) return;

			// Use the explicit owner if given, otherwise the form's Owner property.
			owner = owner ?? form.Owner!;

			Rectangle area;
			if (owner != null && owner.WindowState != FormWindowState.Minimized && owner.Visible)
			{
				area = owner.Bounds;
			}
			else
			{
				// No usable owner: center on the screen that contains the cursor.
				area = Screen.FromPoint(Cursor.Position).WorkingArea;
			}

			int x = area.X + (area.Width - form.Width) / 2;
			int y = area.Y + (area.Height - form.Height) / 2;

			// Keep the window fully on screen.
			Rectangle work = Screen.FromRectangle(area).WorkingArea;
			x = Math.Max(work.Left, Math.Min(x, work.Right - form.Width));
			y = Math.Max(work.Top, Math.Min(y, work.Bottom - form.Height));

			form.StartPosition = FormStartPosition.Manual;
			form.Location = new Point(x, y);
		}
	}
}
