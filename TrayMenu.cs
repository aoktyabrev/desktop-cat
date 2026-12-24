using System;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Menu of the tray icon and of the cat itself. Every choice is applied and saved at once.</summary>
static class TrayMenu
{
    public static Forms.ContextMenuStrip Build(CatWindow window, DesktopIcons icons, Sounds sounds, Settings settings,
        Autostart autostart, Action coatChanged, Action exit)
    {
        var cat = window.Cat;
        var menu = new Forms.ContextMenuStrip();
        Forms.ToolStripMenuItem? bowl = null;

        Forms.ToolStripMenuItem Toggle(string text, bool on, Action<bool> set)
        {
            var i = new Forms.ToolStripMenuItem(text) { Checked = on, CheckOnClick = true };
            i.CheckedChanged += (_, _) => { set(i.Checked); settings.Save(); };
            menu.Items.Add(i);
            return i;
        }

        Forms.ToolStripMenuItem Choice<T>(string text, (string Name, T Value)[] options, Func<T> get, Action<T> set)
        {
            var parent = new Forms.ToolStripMenuItem(text);
            foreach (var (name, value) in options)
                parent.DropDownItems.Add(new Forms.ToolStripMenuItem(name, null, (_, _) => { set(value); settings.Save(); }) { Tag = value });
            parent.DropDownOpening += (_, _) =>
            {
                foreach (Forms.ToolStripMenuItem i in parent.DropDownItems) i.Checked = Equals(i.Tag, get());
            };
            menu.Items.Add(parent);
            return parent;
        }

        menu.Items.Add("Позвать", null, (_, _) => { window.HiddenByUser = false; cat.Call(); });
        menu.Items.Add("Поиграть", null, (_, _) => { window.HiddenByUser = false; cat.Play(); });
        menu.Items.Add("Покормить", null, (_, _) =>
        {
            window.HiddenByUser = false;
            if (cat.Bowl is null) bowl!.Checked = true;
            cat.Bowl!.Fill();
            cat.OfferFood();
        });
        var sleep = menu.Items.Add("Уложить спать", null, (_, _) => cat.ToggleSleep());
        menu.Items.Add(new Forms.ToolStripSeparator());

        var coats = new (string, string)[Coat.All.Count];
        for (int i = 0; i < coats.Length; i++) coats[i] = (Coat.All[i].Name, Coat.All[i].Id);
        Choice("Окрас", coats, () => settings.Coat, id =>
        {
            settings.Coat = id;
            CatPainter.Coat = Coat.Find(id);
            coatChanged();
        });
        Choice("Размер", new[] { ("Маленькая", 0.9), ("Средняя", 1.3), ("Большая", 1.9) }, () => settings.Size,
            v => { settings.Size = v; window.SetSize(v); });
        Choice("Звук", new[] { ("Выключен", 0.0), ("Тихо", 0.25), ("Средне", 0.5), ("Громко", 1.0) }, () => settings.Volume,
            v => { settings.Volume = v; sounds.Volume = v; sounds.Play(CatSound.Meow); });
        menu.Items.Add(new Forms.ToolStripSeparator());

        Toggle("Охотиться на курсор", settings.HuntCursor, v => cat.HuntCursor = settings.HuntCursor = v);
        Toggle("Запрыгивать на окна", settings.ClimbWindows, v => window.ClimbWindows = settings.ClimbWindows = v);
        Toggle("Клубок", settings.Ball, v => window.HasBall = settings.Ball = v);
        bowl = Toggle("Миска", settings.Bowl, v => window.SetBowl(settings.Bowl = v, settings.BowlX));
        Toggle("Коробка", settings.Box, v => window.SetBox(settings.Box = v, settings.BoxX));
        var toys = Toggle("Играть с иконками", settings.PlayWithIcons, v => icons.Enabled = settings.PlayWithIcons = v);
        // Off at every start: the user's layout is touched only on request
        var push = new Forms.ToolStripMenuItem("Сдвигать иконки по-настоящему") { CheckOnClick = true };
        menu.Items.Add(push);
        cat.IconHit += (id, dir) => { if (push.Checked) icons.Push(id, dir); };
        var restore = menu.Items.Add("Вернуть иконки на место", null, (_, _) => { push.Checked = false; icons.Restore(); });
        menu.Items.Add(new Forms.ToolStripSeparator());

        var start = new Forms.ToolStripMenuItem("Запускать вместе с Windows", null, (_, _) => autostart.Enabled = !autostart.Enabled);
        menu.Items.Add(start);
        var hide = menu.Items.Add("Спрятать", null, (_, _) => window.HiddenByUser = !window.HiddenByUser);
        menu.Items.Add("Выход", null, (_, _) => exit());

        menu.Opening += (_, _) =>
        {
            sleep.Text = cat.State == CatState.Sleep ? "Разбудить" : "Уложить спать";
            push.Enabled = toys.Checked && !icons.AutoArrange;
            push.ToolTipText = icons.AutoArrange ? "Мешает «Упорядочить значки автоматически» в меню рабочего стола" : null;
            restore.Enabled = icons.MovedCount > 0;
            restore.Text = icons.MovedCount > 0 ? $"Вернуть иконки на место ({icons.MovedCount})" : "Вернуть иконки на место";
            start.Checked = autostart.Enabled;
            hide.Text = window.HiddenByUser ? "Показать" : "Спрятать";
        };
        return menu;
    }
}
