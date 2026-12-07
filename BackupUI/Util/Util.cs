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

			Rectangle ownerScreen = hasUsableOwner
				? Screen.FromControl(owner!).WorkingArea
				: Screen.FromPoint(Cursor.Position).WorkingArea;
			Rectangle area = hasUsableOwner && form.Width <= owner!.Width && form.Height <= owner.Height
				? owner.Bounds
				: ownerScreen;

			int x = area.Left + (area.Width - form.Width) / 2;
			int y = area.Top + (area.Height - form.Height) / 2;
			int maxX = Math.Max(ownerScreen.Left, ownerScreen.Right - form.Width);
			int maxY = Math.Max(ownerScreen.Top, ownerScreen.Bottom - form.Height);

			form.StartPosition = FormStartPosition.Manual;
			form.Location = new Point(
				Math.Clamp(x, ownerScreen.Left, maxX),
				Math.Clamp(y, ownerScreen.Top, maxY));
		}
	}
}
