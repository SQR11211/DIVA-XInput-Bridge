// Copyright (c) 2026 DIVA XInput Bridge copyright holder.
// SPDX-License-Identifier: GPL-3.0-or-later
//
// This file is part of DIVA XInput Bridge.
// You may redistribute and/or modify this program under the GNU General
// Public License as published by the Free Software Foundation, either
// version 3 of the License, or (at your option) any later version.
// This program comes WITHOUT ANY WARRANTY. See LICENSE or
// <https://www.gnu.org/licenses/> for details.

using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;

[assembly: System.Reflection.AssemblyCopyright("Copyright (c) 2026 DIVA XInput Bridge copyright holder.")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.0.0")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
namespace XInputBridge
{
    static class Program
    {
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();

        internal static void Log(Exception error)
        {
            try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"crash.log"),
                DateTime.Now.ToString("s")+" "+error+Environment.NewLine); }
            catch (Exception e) { Trace.TraceError(e.ToString()); }
        }

        [STAThread]
        static void Main(string[] args)
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                using (var single = new Mutex(true, "DivaXInputBridge_SingleInstance", out bool first))
                {
                    if (!first) { MessageBox.Show("DIVA XInput Bridge 已在執行中 / Already running"); return; }
                    if (Array.IndexOf(args,"--enum") >= 0)
                    {
                        File.WriteAllLines("enum.txt", HidEnumerator.Enumerate().ConvertAll(d => d.Display));
                        return;
                    }
                    using (var form = new MainForm(args))
                    {
                        Application.ThreadException += (s,e) => {
                            Log(e.Exception);
                            form.Quit();
                            MessageBox.Show(e.Exception.Message,"DIVA XInput Bridge");
                        };
                        Application.Run(form);
                    }
                }
            }
            catch (Exception e) { Log(e); MessageBox.Show(e.Message,"DIVA XInput Bridge"); }
        }
    }
}
