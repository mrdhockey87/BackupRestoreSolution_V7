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
		public static void CenterForm(Form form)
		{
			if (form != null && form.Parent != null)
			{
				form.StartPosition = FormStartPosition.Manual;
				form.Location = new Point(form.Parent.Location.X + (form.Parent.Width - form.Width) / 2,
										form.Parent.Location.Y + (form.Parent.Height - form.Height) / 2);
			}
		}
	}
}
