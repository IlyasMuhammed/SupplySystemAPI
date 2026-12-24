using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using SMS.Shared.Licensing;

namespace SMS.LicenceTools;

/// <summary>A problem whose message is for the person using the program.</summary>
internal sealed class ProblemException(string message) : Exception(message);

/// <summary>
/// SMS Licence Maker: for OUR computer only. It turns the text a pharmacy sends (SMS-Licence.exe) into a licence for that one
/// computer until one date. The secret key is made here once, is locked to this Windows user, and leaves only as a
/// password-protected backup. Whoever has it can make licences; without it no licence can be renewed.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SMS Licences");
        if (args.Length > 0)
        {
            // For the package test: <action> --folder F [--text T --pharmacy P --expires yyyy-MM-dd --file F --password W]
            try { return RunAction(args, folder); }
            catch (Exception e) { Console.Write(e.Message); return 1; }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MakerForm(new Office(folder)));
        return 0;
    }

    private static int RunAction(string[] args, string folder)
    {
        string? Get(string name) => Array.IndexOf(args, "--" + name) is var i && i > 0 && i + 1 < args.Length ? args[i + 1] : null;
        var office = new Office(Get("folder") ?? folder);
        switch (args[0])
        {
            case "create-key": office.CreateKey(); return 0;
            case "backup": office.Backup(Get("file")!, Get("password")!); return 0;
            case "restore": office.Restore(Get("file")!, Get("password")!); return 0;
            case "issue":
                if (!LicenceRequest.TryRead(Get("text")!, out var pharmacy, out var computer)) throw new ProblemException(MakerForm.BadText);
                office.Issue(Get("pharmacy") ?? pharmacy, computer, DateTime.ParseExact(Get("expires")!, "yyyy-MM-dd", CultureInfo.InvariantCulture), Get("file")!);
                return 0;
            case "list": Console.Write(string.Join("\n", office.List().Select(l => $"{l.Pharmacy}|{l.Expires}|{l.Computer}"))); return 0;
            case "picture":
                Application.EnableVisualStyles();
                using (var form = new MakerForm(office)) form.SavePicture(Get("file")!, Get("text")!);
                return 0;
            default: throw new ProblemException("Unknown action.");
        }
    }
}

/// <summary>The key and the licences made with it, in Documents\SMS Licences.</summary>
internal sealed class Office(string folder)
{
    public sealed record Made(string Pharmacy, string Issued, string Expires, string Computer, string Id);

    private const int Rounds = 300_000;
    private string KeyFile => Path.Combine(folder, "secret-key.dat");
    private string PublicFile => Path.Combine(folder, "licence-public-key.xml");
    private string ListFile => Path.Combine(folder, "licences.csv");

    public string Folder => folder;
    public bool HasKey => File.Exists(KeyFile);
    public string PublicKey => File.ReadAllText(PublicFile);

    public void CreateKey()
    {
        if (HasKey) throw new ProblemException("There is already a key on this computer. A second key would make every licence given so far useless.");
        using var rsa = new RSACng(3072);
        Save(rsa.ToXmlString(true));
    }

    private void Save(string xml)
    {
        Directory.CreateDirectory(folder);
        using var rsa = new RSACng();
        rsa.FromXmlString(xml);
        File.WriteAllBytes(KeyFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(xml), null, DataProtectionScope.CurrentUser));
        File.WriteAllText(PublicFile, rsa.ToXmlString(false));
    }

    private string SecretKey()
    {
        if (!HasKey) throw new ProblemException("There is no key yet. Make one first.");
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, DataProtectionScope.CurrentUser)); }
        catch (CryptographicException) { throw new ProblemException("The key on this computer belongs to another Windows user. Use \"Restore key\" with your backup file."); }
    }

    // Backup file: HMAC (32) | salt (16) | IV (16) | AES-256-CBC of the key
    public void Backup(string file, string password)
    {
        if (password.Length < 10) throw new ProblemException("Use a password of at least 10 characters.");
        var salt = new byte[16];
        using (var random = RandomNumberGenerator.Create()) random.GetBytes(salt);
        var (aesKey, macKey) = Keys(password, salt);
        using var aes = Aes.Create();
        aes.Key = aesKey;
        aes.GenerateIV();
        var plain = Encoding.UTF8.GetBytes(SecretKey());
        using var lockIt = aes.CreateEncryptor();
        var body = salt.Concat(aes.IV).Concat(lockIt.TransformFinalBlock(plain, 0, plain.Length)).ToArray();
        using var hmac = new HMACSHA256(macKey);
        File.WriteAllBytes(file, hmac.ComputeHash(body).Concat(body).ToArray());
    }

    public void Restore(string file, string password)
    {
        if (HasKey) throw new ProblemException("There is already a key on this computer.");
        var all = File.ReadAllBytes(file);
        if (all.Length < 100) throw new ProblemException("This is not a key backup file.");
        var body = all.Skip(32).ToArray();
        var (aesKey, macKey) = Keys(password, body.Take(16).ToArray());
        using var hmac = new HMACSHA256(macKey);
        if (!hmac.ComputeHash(body).SequenceEqual(all.Take(32))) throw new ProblemException("The password is wrong, or the file is damaged.");
        using var aes = Aes.Create();
        aes.Key = aesKey;
        aes.IV = body.Skip(16).Take(16).ToArray();
        using var open = aes.CreateDecryptor();
        Save(Encoding.UTF8.GetString(open.TransformFinalBlock(body, 32, body.Length - 32)));
    }

    private static (byte[] Aes, byte[] Mac) Keys(string password, byte[] salt)
    {
        using var derive = new Rfc2898DeriveBytes(password, salt, Rounds, HashAlgorithmName.SHA256);
        var bytes = derive.GetBytes(64);
        return (bytes.Take(32).ToArray(), bytes.Skip(32).ToArray());
    }

    public void Issue(string pharmacy, ComputerCode computer, DateTime expires, string file)
    {
        pharmacy = pharmacy.Trim();
        if (pharmacy == "") throw new ProblemException("Write the pharmacy name.");
        if (computer.KnownParts < 2) throw new ProblemException("This computer does not report enough about itself to lock a licence to it. Use another computer.");
        var made = new Made(pharmacy, Iso(DateTime.Today), Iso(expires), computer.ToString(), Guid.NewGuid().ToString("N"));
        var payload = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(
            new { id = made.Id, pharmacy = made.Pharmacy, issued = made.Issued, expires = made.Expires, computer = made.Computer }));
        using var rsa = new RSACng();
        rsa.FromXmlString(SecretKey());
        var signature = rsa.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        File.WriteAllText(file, Convert.ToBase64String(payload) + "." + Convert.ToBase64String(signature));

        if (!File.Exists(ListFile)) File.WriteAllText(ListFile, Row("Pharmacy", "Issued", "Expires", "Computer", "Id"), new UTF8Encoding(true));
        File.AppendAllText(ListFile, Row(made.Pharmacy, made.Issued, made.Expires, made.Computer, made.Id), new UTF8Encoding(false));
    }

    public List<Made> List() => !File.Exists(ListFile) ? [] : File.ReadAllLines(ListFile).Skip(1)
        .Select(line => Regex.Matches(line, "\"((?:[^\"]|\"\")*)\"").Cast<Match>().Select(m => m.Groups[1].Value.Replace("\"\"", "\"")).ToArray())
        .Where(f => f.Length >= 5).Select(f => new Made(f[0], f[1], f[2], f[3], f[4])).ToList();

    private static string Row(params string[] fields) => string.Join(",", fields.Select(f => "\"" + Regex.Replace(f, @"\s+", " ").Replace("\"", "\"\"") + "\"")) + "\r\n";
    private static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

internal sealed class MakerForm : Form
{
    public const string BadText = "The text from the pharmacy is not complete or has a mistake in it. Ask them to click \"Copy text\" and send it again.";

    private readonly Office _office;
    private readonly TextBox _text, _name;
    private readonly Label _read;
    private readonly DateTimePicker _until;
    private readonly ListView _list;
    private readonly Button _make, _newKey, _backup, _restore, _copyPublic;
    private ComputerCode? _computer;

    public MakerForm(Office office)
    {
        _office = office;
        Text = "SMS Licence Maker";
        Font = new Font("Segoe UI", 10);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(640, 640);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;

        Put(new Label { Text = "1. Paste the text the pharmacy sent you" }, 20, 16, 600, 22);
        _text = Put(new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical }, 20, 40, 600, 80);
        _read = Put(new Label(), 20, 124, 600, 22);
        Put(new Label { Text = "2. Check the pharmacy name" }, 20, 152, 600, 22);
        _name = Put(new TextBox { MaxLength = 100 }, 20, 176, 600, 28);
        Put(new Label { Text = "3. The licence ends on" }, 20, 214, 300, 22);
        _until = Put(new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd MMM yyyy" }, 20, 238, 200, 28);
        _make = Put(new Button { Text = "Make the licence" }, 420, 232, 200, 38);
        Put(new Label { Text = "Licences you have made (red: ended, or ends within 30 days)" }, 20, 286, 600, 22);
        _list = Put(new ListView { View = View.Details, FullRowSelect = true }, 20, 310, 600, 224);
        foreach (var (title, width) in new[] { ("Pharmacy", 230), ("Ends", 95), ("Made", 95), ("Computer", 155) }) _list.Columns.Add(title, width);
        Put(new Label { Text = "Your secret key" }, 20, 548, 600, 22);
        _newKey = Put(new Button { Text = "Make my key" }, 20, 574, 140, 36);
        _backup = Put(new Button { Text = "Back up key" }, 170, 574, 140, 36);
        _restore = Put(new Button { Text = "Restore key" }, 320, 574, 140, 36);
        _copyPublic = Put(new Button { Text = "Copy public key" }, 470, 574, 150, 36);

        // A date set before the window exists is not shown.
        Load += (_, _) => { _until.MinDate = DateTime.Today; _until.Value = DateTime.Today.AddYears(1); };
        _text.TextChanged += (_, _) => ReadText();
        _make.Click += (_, _) => Try(MakeLicence);
        _newKey.Click += (_, _) => Try(() =>
        {
            _office.CreateKey();
            RefreshList();
            Info("Your key is ready. Now save a backup of it on a USB.");
            if (!SaveBackup()) Info("No backup was saved. Click \"Back up key\" before you make the first licence.");
        });
        _backup.Click += (_, _) => Try(() => SaveBackup());
        _restore.Click += (_, _) => Try(() =>
        {
            using var open = new OpenFileDialog { Filter = "SMS key backup|*.smskey" };
            if (open.ShowDialog(this) != DialogResult.OK || AskPassword("Password of the backup", false) is not { } password) return;
            _office.Restore(open.FileName, password);
            RefreshList();
            Info("Your key is back.");
        });
        _copyPublic.Click += (_, _) => Try(() =>
        {
            Clipboard.SetText(_office.PublicKey);
            Info("The public key is copied. It is safe to share: it can check licences but not make them.");
        });
        RefreshList();
    }

    private void ReadText()
    {
        _computer = null;
        if (_text.Text.Trim() == "") { _read.Text = ""; return; }
        if (LicenceRequest.TryRead(_text.Text, out var pharmacy, out var computer))
        {
            _computer = computer;
            if (pharmacy != "") _name.Text = pharmacy;
            _read.ForeColor = Color.DarkGreen;
            _read.Text = $"The computer code is correct ({computer.KnownParts} of {ComputerCode.Parts} parts known).";
        }
        else
        {
            _read.ForeColor = Color.Firebrick;
            _read.Text = "This text is not complete. Ask the pharmacy to copy and send it again.";
        }
    }

    private void MakeLicence()
    {
        if (_computer is null) throw new ProblemException(BadText);
        var name = _name.Text.Trim();
        var code = _computer.ToString();
        var made = _office.List();
        var days = (_until.Value.Date - DateTime.Today).Days;
        if (days < 28 && !Sure($"This licence ends on {_until.Value:dd MMM yyyy}, in {days} day(s).\n\nIs that right?")) return;
        if (made.LastOrDefault(l => l.Computer == code && !Same(l.Pharmacy, name)) is { } other
            && !Sure($"This computer already has a licence for {other.Pharmacy}.\n\nMake one for {name} anyway?")) return;
        if (made.LastOrDefault(l => l.Computer != code && Same(l.Pharmacy, name)) is { } elsewhere
            && !Sure($"{name} already has a licence on ANOTHER computer, until {elsewhere.Expires}. It keeps working there until that date.\n\nMake a second one for this computer?")) return;

        var safeName = string.Concat(name.Split(Path.GetInvalidFileNameChars()));
        using var save = new SaveFileDialog { InitialDirectory = _office.Folder, Filter = "SMS licence|*.lic", FileName = $"{safeName} {_until.Value:yyyy-MM-dd}.lic" };
        if (name != "" && save.ShowDialog(this) != DialogResult.OK) return;
        _office.Issue(name, _computer, _until.Value, save.FileName);
        _text.Text = _name.Text = "";
        RefreshList();
        Info("The licence is saved. Send this file to the pharmacy:\n" + save.FileName);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);

    private bool SaveBackup()
    {
        using var save = new SaveFileDialog { Title = "Save the key backup on a USB", FileName = "SMS-key-backup.smskey", Filter = "SMS key backup|*.smskey" };
        if (save.ShowDialog(this) != DialogResult.OK || AskPassword("Password for the backup", true) is not { } password) return false;
        _office.Backup(save.FileName, password);
        Info("The backup is saved. Keep the USB in a safe place and remember the password.\n\nWithout this key you cannot renew any licence.");
        return true;
    }

    private string? AskPassword(string title, bool twice)
    {
        using var ask = new Form { Text = title, Font = Font, ClientSize = new Size(380, 170), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
        var label = new Label { Left = 16, Top = 12, Width = 350, Text = twice ? "Password (10 or more characters), twice:" : "Password of the backup file:" };
        var first = new TextBox { Left = 16, Top = 40, Width = 345, UseSystemPasswordChar = true };
        var second = new TextBox { Left = 16, Top = 74, Width = 345, UseSystemPasswordChar = true, Visible = twice };
        var ok = new Button { Left = 261, Top = 118, Width = 100, Height = 32, Text = "OK", DialogResult = DialogResult.OK };
        ask.Controls.AddRange([label, first, second, ok]);
        ask.AcceptButton = ok;
        if (ask.ShowDialog(this) != DialogResult.OK) return null;
        if (twice && first.Text != second.Text) throw new ProblemException("The two passwords are different.");
        return first.Text;
    }

    private void RefreshList()
    {
        var has = _office.HasKey;
        _newKey.Enabled = _restore.Enabled = !has;
        _backup.Enabled = _copyPublic.Enabled = _make.Enabled = has;
        _list.Items.Clear();
        foreach (var l in _office.List().OrderBy(l => l.Expires, StringComparer.Ordinal))
        {
            var row = _list.Items.Add(new ListViewItem([l.Pharmacy, l.Expires, l.Issued, l.Computer.Substring(0, Math.Min(15, l.Computer.Length)) + "..."]));
            if (DateTime.TryParse(l.Expires, CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) && end < DateTime.Today.AddDays(30)) row.ForeColor = Color.Firebrick;
        }
    }

    private void Try(Action work)
    {
        try { work(); }
        catch (Exception e) when (e is ProblemException or IOException or UnauthorizedAccessException or CryptographicException or System.Runtime.InteropServices.ExternalException)
        {
            MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Info(string message) => MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    private bool Sure(string message) => MessageBox.Show(this, message, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private T Put<T>(T control, int x, int y, int w, int h) where T : Control
    {
        control.SetBounds(x, y, w, h);
        Controls.Add(control);
        return control;
    }

    public void SavePicture(string file, string text)
    {
        Show();
        Application.DoEvents();
        _text.Text = text;
        if (_computer is null) throw new ProblemException("The window did not read the text.");
        if (_until.Value.Date != DateTime.Today.AddYears(1)) throw new ProblemException("The window does not start one year ahead.");
        Application.DoEvents();
        using var picture = new Bitmap(Width, Height);
        DrawToBitmap(picture, new Rectangle(0, 0, Width, Height));
        picture.Save(file);
    }
}
