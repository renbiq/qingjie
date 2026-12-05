using System.Drawing;
using System.Windows.Forms;

namespace QingJie
{
    internal static class AppIcon
    {
        private static Icon current;

        public static Icon Current
        {
            get
            {
                if (current == null)
                {
                    try { current = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
                    catch { current = SystemIcons.Application; }
                    if (current == null) current = SystemIcons.Application;
                }
                return current;
            }
        }
    }
}
