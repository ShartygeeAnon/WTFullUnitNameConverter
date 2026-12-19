using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WTFullUnitNameConverter
{
    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(uint processId);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int handle);

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
                return 0;
            }

            // WinExe keeps double-click launches console-free. Preserve inherited
            // pipes when invoked by a script, otherwise use the parent terminal.
            IntPtr stdout = GetStdHandle(-11);
            bool terminal = (stdout != IntPtr.Zero && stdout != new IntPtr(-1)) || AttachConsole(uint.MaxValue);
            bool silent = args.Any(a => a.Equals("-silent", StringComparison.OrdinalIgnoreCase)
                                    || a.Equals("--silent", StringComparison.OrdinalIgnoreCase));
            string result;
            int code;
            try { code = CommandLine.Parse(args).Run(out result); }
            catch (ArgumentException ex) { result = ex.Message; code = 2; }
            catch (Exception ex) { result = ex.Message; code = 1; }

            if (terminal)
            {
                if (code == 0) Console.WriteLine(result);
                else Console.Error.WriteLine(result);
            }
            else if (!silent)
                MessageBox.Show(result, "War Thunder Full Unit Name Converter", MessageBoxButtons.OK,
                    code == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            return code;
        }
    }
}
