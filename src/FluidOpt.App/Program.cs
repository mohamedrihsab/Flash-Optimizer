using System.Runtime.InteropServices;
using FluidOpt.Core;

namespace FluidOpt.App;

public static partial class Program
{
    private const int AttachParentProcess = -1;

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int dwProcessId);

    [STAThread]
    public static int Main(string[] args)
    {
        var isReadOnlyHelp = args.Any(a => a is "--help" or "-h" or "--drift-check");

        // Enforce real Administrator elevation at runtime if launched non-elevated
        if (!isReadOnlyHelp && !SystemHelpers.IsProcessElevated())
        {
            if (SystemHelpers.RelaunchAsAdministrator(args))
                return 0;
        }

        // Enable Win32 maintenance token privileges immediately via Rust core
        try { NativeCore.EnablePrivilegesRaw(); } catch { }

        if (args.Length > 0)
        {
            AttachConsole(AttachParentProcess);
            return CliRunner.Run(args);
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
