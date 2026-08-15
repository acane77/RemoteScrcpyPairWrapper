using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RemoteScrcpyPairWrapper
{
    public partial class Form1 : Form
    {
        public Form1()
        {
            InitializeComponent();

            button1.Click += button1_Click;
            button2.Click += button2_Click;
            button3.Click += button3_Click;
        }

        private async void Form1_Load(object sender, EventArgs e)
        {
            await RefreshDevicesAsync(true);
        }

        private async void button1_Click(object sender, EventArgs e)
        {
            string pairAddress;
            string pairCode;
            if (!TryGetPairingDetails(out pairAddress, out pairCode))
            {
                return;
            }

            button1.Enabled = false;
            try
            {
                ProcessResult result = await RunProcessAsync(GetToolPath("adb.exe"), "pair " + QuoteArgument(pairAddress), pairCode);
                if (result.ExitCode != 0)
                {
                    MessageBox.Show("ADB pairing failed.\r\n\r\n" + GetProcessMessage(result), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                MessageBox.Show("ADB pairing completed successfully.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                await RefreshDevicesAsync(true);
            }
            catch (Exception exception)
            {
                MessageBox.Show("Could not start ADB.\r\n\r\n" + exception.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                button1.Enabled = true;
            }
        }

        private async void button3_Click(object sender, EventArgs e)
        {
            await RefreshDevicesAsync(true);
        }

        private void button2_Click(object sender, EventArgs e)
        {
            string serial = comboBox1.SelectedItem as string;
            if (string.IsNullOrEmpty(serial))
            {
                MessageBox.Show("Select an available device first.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (numericUpDown1.Value < 1)
            {
                MessageBox.Show("Window width must be at least 1 px.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string arguments = "-s " + QuoteArgument(serial) + " --window-width " + decimal.ToInt32(numericUpDown1.Value);
            if (checkBox1.Checked)
            {
                arguments += " -S";
            }

            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = GetToolPath("scrcpy.exe"),
                    Arguments = arguments,
                    WorkingDirectory = GetToolsDirectory(),
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using (Process process = Process.Start(startInfo))
                {
                    // scrcpy owns its own lifetime; this wrapper does not wait for it.
                }
            }
            catch (Exception exception)
            {
                MessageBox.Show("Could not start scrcpy.\r\n\r\n" + exception.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task RefreshDevicesAsync(bool showErrors)
        {
            button3.Enabled = false;
            try
            {
                ProcessResult result = await RunProcessAsync(GetToolPath("adb.exe"), "devices", null);
                if (result.ExitCode != 0)
                {
                    if (showErrors)
                    {
                        MessageBox.Show("Could not retrieve the ADB device list.\r\n\r\n" + GetProcessMessage(result), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    return;
                }

                comboBox1.BeginUpdate();
                try
                {
                    comboBox1.Items.Clear();
                    string[] lines = result.StandardOutput.Replace("\r", string.Empty).Split('\n');
                    foreach (string line in lines)
                    {
                        string[] columns = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                        if (columns.Length >= 2 && columns[1] == "device")
                        {
                            comboBox1.Items.Add(columns[0]);
                        }
                    }

                    if (comboBox1.Items.Count > 0)
                    {
                        comboBox1.SelectedIndex = 0;
                    }
                }
                finally
                {
                    comboBox1.EndUpdate();
                }
            }
            catch (Exception exception)
            {
                if (showErrors)
                {
                    MessageBox.Show("Could not start ADB.\r\n\r\n" + exception.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                button3.Enabled = true;
            }
        }

        private bool TryGetPairingDetails(out string pairAddress, out string pairCode)
        {
            pairAddress = textBox1.Text.Trim();
            pairCode = textBox2.Text.Trim();

            int separatorIndex = pairAddress.LastIndexOf(':');
            int port;
            bool hasValidPort = separatorIndex > 0 && int.TryParse(pairAddress.Substring(separatorIndex + 1), out port) && port >= 1 && port <= 65535;
            if (!hasValidPort)
            {
                MessageBox.Show("Enter the pairing address as IP address and port, for example 192.168.1.11:23456.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            if (pairCode.Length != 6 || !IsDigitsOnly(pairCode))
            {
                MessageBox.Show("Pair code must contain exactly 6 digits.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            return true;
        }

        private static bool IsDigitsOnly(string value)
        {
            foreach (char character in value)
            {
                if (character < '0' || character > '9')
                {
                    return false;
                }
            }

            return true;
        }

        private static async Task<ProcessResult> RunProcessAsync(string fileName, string arguments, string standardInput)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = GetToolsDirectory(),
                UseShellExecute = false,
                RedirectStandardInput = standardInput != null,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using (Process process = new Process { StartInfo = startInfo })
            {
                process.Start();
                Task<string> standardOutputTask = process.StandardOutput.ReadToEndAsync();
                Task<string> standardErrorTask = process.StandardError.ReadToEndAsync();

                if (standardInput != null)
                {
                    await process.StandardInput.WriteLineAsync(standardInput);
                    process.StandardInput.Close();
                }

                await Task.WhenAll(standardOutputTask, standardErrorTask, Task.Run(() => process.WaitForExit()));
                return new ProcessResult(process.ExitCode, standardOutputTask.Result, standardErrorTask.Result);
            }
        }

        private static string GetToolsDirectory()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "scrcpy_bin");
        }

        private static string GetToolPath(string fileName)
        {
            string toolPath = Path.Combine(GetToolsDirectory(), fileName);
            if (!File.Exists(toolPath))
            {
                throw new FileNotFoundException("The required program was not found.", toolPath);
            }

            return toolPath;
        }

        private static string QuoteArgument(string argument)
        {
            return "\"" + argument.Replace("\"", "\\\"") + "\"";
        }

        private sealed class ProcessResult
        {
            public ProcessResult(int exitCode, string standardOutput, string standardError)
            {
                ExitCode = exitCode;
                StandardOutput = standardOutput;
                StandardError = standardError;
            }

            public int ExitCode { get; private set; }
            public string StandardOutput { get; private set; }
            public string StandardError { get; private set; }
        }

        private static string GetProcessMessage(ProcessResult result)
        {
            string message = (result.StandardError + "\r\n" + result.StandardOutput).Trim();
            return string.IsNullOrEmpty(message) ? "ADB returned exit code " + result.ExitCode + "." : message;
        }
    }
}
