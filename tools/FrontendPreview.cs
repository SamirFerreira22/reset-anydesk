using System;
using System.Threading;
using System.Windows.Forms;

namespace ResetAnyDesk
{
    internal static class FrontendPreview
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(CreateWindow());
        }

        internal static ResetForm CreateWindow()
        {
            return new ResetForm(delegate
            {
                Thread.Sleep(900);
                return new ResetResult { Found = 1 };
            }, preview: true);
        }
    }
}
