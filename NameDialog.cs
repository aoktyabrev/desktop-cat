using System.Linq;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Small window for the name of a cat.</summary>
static class NameDialog
{
    const int Longest = 16;             // must fit into the bubble over the cat
    static bool _open;

    /// <summary>One short line, whatever was typed, pasted or written into the settings file.</summary>
    public static string Clean(string? name)
    {
        string s = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (s.Length <= Longest) return s;
        return s[..(char.IsHighSurrogate(s[Longest - 1]) ? Longest - 1 : Longest)].Trim();
    }

    /// <summary>False when nothing was changed. An empty name means that the cat has none.</summary>
    public static bool Ask(string title, ref string name)
    {
        if (_open) return false;
        _open = true;
        try
        {
            using var form = new Forms.Form
            {
                Text = title, Font = new System.Drawing.Font("Segoe UI", 10), AutoScaleMode = Forms.AutoScaleMode.Font,
                FormBorderStyle = Forms.FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, TopMost = true,
                StartPosition = Forms.FormStartPosition.CenterScreen, ClientSize = new System.Drawing.Size(280, 96)
            };
            var text = new Forms.TextBox { Left = 12, Top = 14, Width = 256, MaxLength = Longest, Text = name };
            var ok = new Forms.Button { Text = "Готово", Left = 72, Top = 54, Width = 94, Height = 32, DialogResult = Forms.DialogResult.OK };
            var cancel = new Forms.Button { Text = "Отмена", Left = 174, Top = 54, Width = 94, Height = 32, DialogResult = Forms.DialogResult.Cancel };
            form.Controls.AddRange(new Forms.Control[] { text, ok, cancel });
            (form.AcceptButton, form.CancelButton) = (ok, cancel);
            if (form.ShowDialog() != Forms.DialogResult.OK) return false;
            name = Clean(text.Text);
            return true;
        }
        finally { _open = false; }
    }
}
