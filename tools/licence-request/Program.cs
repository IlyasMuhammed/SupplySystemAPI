using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using SMS.API.Licensing;
using SMS.Shared.Licensing;

namespace SMS.LicenceTools;

/// <summary>
/// What the pharmacy double-clicks: it asks the pharmacy's name, reads this computer and makes the text to send us; later it loads
/// the licence file we send back, starting SMS again when it is not running. SMS itself checks the licence, not this program.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // For scripts and the package test: --request <pharmacy>, --load <file>, --picture <png>
        try
        {
            if (args.Length == 2 && args[0] == "--request") { Console.Write(LicenceRequest.Write(args[1], ThisComputer.Read())); return 0; }
            if (args.Length == 2 && args[0] == "--load")
            {
                var (ok, message) = Task.Run(() => Sms.LoadAsync(File.ReadAllText(args[1]), _ => { })).Result;
                Console.Write(message);
                return ok ? 0 : 1;
            }
        }
        catch (Exception e) { Console.Write(e.GetBaseException().Message); return 1; }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var form = new LicenceForm();
        if (args.Length == 2 && args[0] == "--picture") { form.SavePicture(args[1]); return 0; }
        Application.Run(form);
        return 0;
    }
}

/// <summary>SMS on this computer, as Install-SMS.ps1 sets it up.</summary>
internal static class Sms
{
    public const string Url = "http://localhost:8085";
    private const string Folder = @"C:\SMS\App";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public static async Task<(bool Ok, string Message)> LoadAsync(string licence, Action<string> progress)
    {
        if (!Directory.Exists(Folder)) return (false, "SMS is not installed on this computer yet. Install it first, then load the licence.");
        if (!await IsRunningAsync())
        {
            progress("SMS is not running. Starting it...");
            Restart();
            if (!await WaitAsync()) return (false, "SMS did not start. Restart the computer and try again, or call us.");
        }
        progress("Checking the licence...");
        using var body = new StringContent(new JavaScriptSerializer().Serialize(new { licence }), Encoding.UTF8, "application/json");
        using var answer = await Http.PostAsync(Url + "/api/licence/activate", body);
        var json = new JavaScriptSerializer().DeserializeObject(await answer.Content.ReadAsStringAsync()) as Dictionary<string, object?>;
        if (!answer.IsSuccessStatusCode) return (false, json?.TryGetValue("message", out var m) == true && m is string s && s != "" ? s : "SMS did not accept the licence. Call us.");
        var expires = json?.TryGetValue("result", out var r) == true && r is Dictionary<string, object?> d && d.TryGetValue("expires", out var e) ? e as string : null;
        return (true, DateTime.TryParse(expires, out var end) ? $"The licence is active until {end:dd MMM yyyy}." : "The licence is active.");
    }

    public static async Task<bool> IsRunningAsync()
    {
        try { using var r = await Http.GetAsync(Url + "/api/licence/status"); return r.IsSuccessStatusCode; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return false; }
    }

    public static async Task<bool> WaitAsync()
    {
        for (var until = DateTime.UtcNow.AddMinutes(4); DateTime.UtcNow < until; await Task.Delay(2000))
            if (await IsRunningAsync()) return true;
        return false;
    }

    /// <summary>Windows asks for permission first. The "SMS Pharmacy" task starts SMS again by itself a few seconds after it stops.</summary>
    public static void Restart()
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c taskkill /f /im SMS.API.exe & schtasks /run /tn \"SMS Pharmacy\"")
        {
            Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden
        });
        p?.WaitForExit(30_000);
    }
}

internal sealed class LicenceForm : Form
{
    private readonly ComputerCode _computer = ThisComputer.Read();
    private readonly TextBox _name, _text;
    private readonly Button _copy, _load, _restart;
    private readonly Label _status;

    public LicenceForm()
    {
        Text = "SMS Licence";
        Font = new Font("Segoe UI", 10);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(600, 470);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;

        Put(new Label { Text = "1. Write the name of your pharmacy" }, 20, 18, 560, 22);
        _name = Put(new TextBox { MaxLength = 100 }, 20, 42, 560, 28);
        Put(new Label { Text = "2. Copy this text and send it to us on WhatsApp or by email" }, 20, 84, 560, 22);
        _text = Put(new TextBox { Multiline = true, ReadOnly = true, BackColor = Color.White }, 20, 108, 560, 92);
        _copy = Put(new Button { Text = "Copy text", Enabled = false }, 20, 208, 150, 36);
        Put(new Label { Text = "3. When we send your licence file, save it and load it here" }, 20, 266, 560, 22);
        _load = Put(new Button { Text = "Load licence file" }, 20, 292, 190, 40);
        _restart = Put(new Button { Text = "Restart SMS" }, 222, 292, 130, 40);
        _status = Put(new Label(), 20, 350, 560, 100);

        _name.TextChanged += (_, _) => ShowText();
        _copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(_text.Text); Say("Copied. Now paste it in WhatsApp or an email and send it to us.", true); }
            catch (System.Runtime.InteropServices.ExternalException) { Say("The text could not be copied. Click in the box, press Ctrl+A and then Ctrl+C.", false); }
        };
        _load.Click += async (_, _) => await BusyAsync(LoadFileAsync);
        _restart.Click += async (_, _) => await BusyAsync(async () =>
        {
            Say("Restarting SMS. This can take a minute...", true);
            await Task.Run(Sms.Restart);
            await Task.Delay(3000);
            var up = await Sms.WaitAsync();
            Say(up ? "SMS is running." : "SMS did not start. Restart the computer, or call us.", up);
        });
        ShowText();
    }

    private void ShowText()
    {
        var ready = _name.Text.Trim() != "" && _computer.KnownParts >= 2;
        _copy.Enabled = ready;
        _text.Text = ready ? LicenceRequest.Write(_name.Text, _computer) : "";
        if (_computer.KnownParts < 2) Say("This computer does not report enough about itself for a licence. Call us.", false);
    }

    private async Task LoadFileAsync()
    {
        using var open = new OpenFileDialog { Title = "Choose the licence file we sent you", Filter = "SMS licence (*.lic)|*.lic|All files|*.*" };
        if (open.ShowDialog(this) != DialogResult.OK) return;
        if (new FileInfo(open.FileName).Length > 20_000) { Say("This is not an SMS licence file.", false); return; }
        var licence = File.ReadAllText(open.FileName);
        var (ok, message) = await Sms.LoadAsync(licence, m => Say(m, true));
        Say(message, ok);
        if (ok && MessageBox.Show(this, message + "\n\nOpen SMS now?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            Process.Start(new ProcessStartInfo(Sms.Url) { UseShellExecute = true });
    }

    private async Task BusyAsync(Func<Task> work)
    {
        _load.Enabled = _restart.Enabled = false;
        try { await work(); }
        catch (Win32Exception) { Say("Windows did not give permission. Try again and click Yes.", false); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or ArgumentException) { Say("It did not work: " + e.GetBaseException().Message, false); }
        finally { _load.Enabled = _restart.Enabled = true; }
    }

    private void Say(string message, bool good)
    {
        _status.ForeColor = good ? Color.DarkGreen : Color.Firebrick;
        _status.Text = message;
    }

    private T Put<T>(T control, int x, int y, int w, int h) where T : Control
    {
        control.SetBounds(x, y, w, h);
        Controls.Add(control);
        return control;
    }

    public void SavePicture(string file)
    {
        _name.Text = "Al-Shifa Pharmacy";
        Show();
        Application.DoEvents();
        using var picture = new Bitmap(Width, Height);
        DrawToBitmap(picture, new Rectangle(0, 0, Width, Height));
        picture.Save(file);
    }
}
