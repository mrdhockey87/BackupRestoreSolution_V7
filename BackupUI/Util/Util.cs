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

			owner ??= form.Owner;
			owner ??= Form.ActiveForm != form ? Form.ActiveForm : null;

			CenterFormNow(form, owner);

			if (form.IsHandleCreated && form.Visible)
			{
				return;
			}

			EventHandler? shownHandler = null;
			shownHandler = (_, _) =>
			{
				form.Shown -= shownHandler;
				form.BeginInvoke(() =>
				{
					if (!form.IsDisposed && !form.Disposing)
					{
						CenterFormNow(form, owner);
					}
				});
			};
			form.Shown += shownHandler;
		}

		private static void CenterFormNow(Form form, Form? owner)
		{
			bool hasUsableOwner = owner is not null &&
				!owner.IsDisposed &&
				owner.WindowState != FormWindowState.Minimized &&
				owner.Visible;

			Rectangle screen = hasUsableOwner
				? Screen.FromRectangle(owner!.DesktopBounds).WorkingArea
				: Screen.FromPoint(Cursor.Position).WorkingArea;
			Rectangle area = hasUsableOwner ? owner!.DesktopBounds : screen;

			int formWidth = Math.Min(form.Width, screen.Width);
			int formHeight = Math.Min(form.Height, screen.Height);
			int x = area.Left + (area.Width - formWidth) / 2;
			int y = area.Top + (area.Height - formHeight) / 2;
			int maxX = Math.Max(screen.Left, screen.Right - formWidth);
			int maxY = Math.Max(screen.Top, screen.Bottom - formHeight);

			form.StartPosition = FormStartPosition.Manual;
			form.Location = new Point(
				Math.Clamp(x, screen.Left, maxX),
				Math.Clamp(y, screen.Top, maxY));
		}
	}
}
