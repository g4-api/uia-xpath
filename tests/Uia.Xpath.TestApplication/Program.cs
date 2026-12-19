using System.Diagnostics;
using System.Globalization;

namespace Uia.Xpath.TestApplication
{
    /// <summary>
    /// Hosts a repeatable UIA tree in a process separate from the test or benchmark client.
    /// </summary>
    internal static class Program
    {
        #region *** Methods      ***

        [STAThread]
        private static void Main(string[] args)
        {
            // Use a separate UI thread and process so synchronous UIA calls cannot block the provider.
            ApplicationConfiguration.Initialize();

            // A borderless window excludes system caption buttons from the known result counts.
            using var window = new Form
            {
                Text = args.Length > 1 ? args[1] : "XPath fixture",
                Width = 480,
                Height = 360,
                FormBorderStyle = FormBorderStyle.None
            };

            // The default creates the two branches used by the expression tests.
            var count = args.Length == 0
                ? 2
                : int.Parse(args[0], CultureInfo.InvariantCulture);

            for (var index = 0; index < count; index++)
            {
                // Two identically structured branches expose accidental first-parent selection.
                var group = new GroupBox { Text = $"Row {index}", Top = index * 110, Width = 440, Height = 100 };
                var save = new Button { Text = "Save", Name = $"save{index}", Left = 10, Top = 20 };
                var other = new Button { Text = $"Other {index}", Left = 100, Top = 20 };
                var input = new TextBox { Text = $"Value {index}", Left = 10, Top = 55, Name = $"input{index}" };

                // Registration order establishes the sibling axes used by the navigation tests.
                group.Controls.AddRange(save, other, input);

                window.Controls.Add(group);
            }

            // A fixed sentinel lets tests verify that projected text never reveals password values.
            var secret = new TextBox { UseSystemPasswordChar = true, Text = "hidden-sentinel", Top = 245 };
            window.Controls.Add(secret);

            // Start the message loop only after all fixture controls have been registered.
            Application.Run(window);
        }

        #endregion
    }

    /// <summary>
    /// Owns a private fixture process and closes only that process when the test completes.
    /// </summary>
    public sealed class Fixture : IDisposable
    {
        #region *** Fields       ***

        // Retain the process handle so cleanup cannot target a different application.
        private readonly Process _process;

        #endregion

        #region *** Constructors ***

        /// <summary>
        /// Starts a Windows Forms provider with the requested number of repeated groups.
        /// </summary>
        public Fixture(int groups) : this(groups, title: "XPath fixture")
        {
        }

        /// <summary>
        /// Opens a uniquely named window so parallel instances can expose identical child controls.
        /// </summary>
        /// <param name="groups">Number of repeated rows.</param>
        /// <param name="title">The accessible window name used by desktop locators.</param>
        public Fixture(int groups, string title)
        {
            // Run the copied application using its own runtime configuration.
            var path = Path.ChangeExtension(typeof(Fixture).Assembly.Location, ".exe");
            var start = new ProcessStartInfo(path);
            start.ArgumentList.Add(groups.ToString(CultureInfo.InvariantCulture));
            start.ArgumentList.Add(title);

            // Own only this process so simultaneous fixtures can close independently.
            _process = Process.Start(start)!;

            try
            {
                // Wait for a real window handle before handing control to the UIA client.
                var ready = SpinWait.SpinUntil(
                    () =>
                    {
                        _process.Refresh();

                        return _process.MainWindowHandle != IntPtr.Zero;
                    },
                    TimeSpan.FromSeconds(12)
                );

                if (!ready)
                {
                    throw new TimeoutException("The UIA fixture did not open.");
                }

                // Wait for the form to process initial layout before the client reads its tree.
                _process.WaitForInputIdle(5000);
            }
            catch
            {
                // Dispose even when the constructor cannot deliver a usable window.
                Dispose();
                throw;
            }
        }

        #endregion

        #region *** Properties   ***

        /// <summary>
        /// Exposes the fixture window for native ElementFromHandle lookup.
        /// </summary>
        public IntPtr Handle => _process.MainWindowHandle;

        #endregion

        #region *** Methods      ***

        /// <summary>
        /// Closes the owned fixture, terminating it only if normal shutdown stalls.
        /// </summary>
        public void Dispose()
        {
            // Do not wait indefinitely for a test provider that stopped responding.
            if (!_process.HasExited)
            {
                _process.CloseMainWindow();

                if (!_process.WaitForExit(2000))
                {
                    _process.Kill();
                }
            }

            // Release the native handle after shutdown or a failed startup.
            _process.Dispose();
        }

        #endregion
    }
}
