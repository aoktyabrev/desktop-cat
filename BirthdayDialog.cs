using System;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Small window for the user's birthday; the year is not asked.</summary>
static class BirthdayDialog
{
    static readonly string[] Months = { "января", "февраля", "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря" };
    static bool _open;

    public static string Words((int Day, int Month) d) => $"{d.Day} {Months[d.Month - 1]}";

    /// <summary>False when nothing was changed. The date is null when it was removed.</summary>
    public static bool Ask(ref (int Day, int Month)? date)
    {
        if (_open) return false;
        _open = true;
        try
        {
            using var form = new Forms.Form
            {
                Text = "День рождения", Font = new System.Drawing.Font("Segoe UI", 10), AutoScaleMode = Forms.AutoScaleMode.Font,
                FormBorderStyle = Forms.FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, TopMost = true,
                StartPosition = Forms.FormStartPosition.CenterScreen, ClientSize = new System.Drawing.Size(320, 132)
            };
            var note = new Forms.Label { Left = 12, Top = 12, Width = 296, Height = 24, Text = "Хранится только на этом компьютере" };
            var day = new Forms.NumericUpDown { Left = 12, Top = 42, Width = 70, Minimum = 1, Maximum = 31 };
            var month = new Forms.ComboBox { Left = 92, Top = 42, Width = 216, DropDownStyle = Forms.ComboBoxStyle.DropDownList };
            month.Items.AddRange(Months);
            month.SelectedIndexChanged += (_, _) => day.Maximum = DateTime.DaysInMonth(2024, month.SelectedIndex + 1);
            month.SelectedIndex = (date?.Month ?? 1) - 1;
            day.Value = date?.Day ?? 1;
            var remove = new Forms.Button { Text = "Убрать", Left = 12, Top = 88, Width = 90, Height = 32, DialogResult = Forms.DialogResult.No, Enabled = date is not null };
            var ok = new Forms.Button { Text = "Готово", Left = 114, Top = 88, Width = 94, Height = 32, DialogResult = Forms.DialogResult.OK };
            var cancel = new Forms.Button { Text = "Отмена", Left = 214, Top = 88, Width = 94, Height = 32, DialogResult = Forms.DialogResult.Cancel };
            form.Controls.AddRange(new Forms.Control[] { note, day, month, remove, ok, cancel });
            (form.AcceptButton, form.CancelButton) = (ok, cancel);
            var answer = form.ShowDialog();
            if (answer == Forms.DialogResult.OK) date = ((int)day.Value, month.SelectedIndex + 1);
            else if (answer == Forms.DialogResult.No) date = null;
            else return false;
            return true;
        }
        finally { _open = false; }
    }
}
