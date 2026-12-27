using System;
using System.Linq;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Menu of the tray icon and of the cat itself. Every choice is applied and saved at once.</summary>
static class TrayMenu
{
    public static Forms.ContextMenuStrip Build(Household home, DesktopIcons icons, Sounds sounds, Settings settings,
        Autostart autostart, Action trayChanged, Action exit)
    {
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

        menu.Items.Add("Позвать", null, (_, _) => { home.HiddenByUser = false; foreach (var c in home.Cats) c.Call(); });
        menu.Items.Add("Поиграть", null, (_, _) => { home.HiddenByUser = false; foreach (var c in home.Cats) c.Play(); });
        menu.Items.Add("Покормить", null, (_, _) =>
        {
            home.HiddenByUser = false;
            if (!bowl!.Checked) bowl.Checked = true;
            home.Feed();
        });
        var sleep = menu.Items.Add("Уложить спать", null, (_, _) =>
        {
            bool wake = home.Cats.All(q => q.Asleep);
            foreach (var c in home.Cats) if (wake || !c.Asleep) c.ToggleSleep();
        });
        var house = menu.Items.Add("Отправить в домик", null, (_, _) =>
        {
            home.HiddenByUser = false;
            bool back = home.Cats.All(q => q.State == CatState.Home);
            foreach (var c in home.Cats) if (back) c.ComeOut(); else c.SendHome();
        });
        menu.Items.Add(new Forms.ToolStripSeparator());

        var coats = new (string, string)[Coat.All.Count];
        for (int i = 0; i < coats.Length; i++) coats[i] = (Coat.All[i].Name, Coat.All[i].Id);
        Choice("Окрас", coats, () => settings.Coat, id =>
        {
            settings.Coat = id;
            home.First.Coat = Coat.Find(id);
            trayChanged();
        });

        // Texts of the name items are set when the menu opens
        Forms.ToolStripMenuItem NameItem(string title, Func<string> get, Action<string> set, Func<Cat?> whose)
        {
            var i = new Forms.ToolStripMenuItem(title + "…", null, (_, _) =>
            {
                string name = get();
                if (!NameDialog.Ask(title, ref name)) return;
                set(name);
                settings.Save();
                trayChanged();
                whose()?.Introduce(name);
            });
            menu.Opening += (_, _) => i.Text = get() == "" ? title + "…" : $"{title}: {get().Replace("&", "&&")}";
            menu.Items.Add(i);
            return i;
        }

        var tempers = new (string, string)[Temper.All.Count];
        for (int i = 0; i < tempers.Length; i++) tempers[i] = (Temper.All[i].Name, Temper.All[i].Id);
        Choice("Характер", tempers, () => settings.Temper, id => home.First.Temper = Temper.Find(settings.Temper = id));
        NameItem("Имя", () => settings.Name, v => settings.Name = v, () => home.First);

        var second = new System.Collections.Generic.List<Forms.ToolStripMenuItem>();
        Toggle("Вторая кошка", settings.SecondCat, v =>
        {
            settings.SecondCat = v;
            if (v) home.AddSecond(new Cat { Coat = Coat.Find(settings.SecondCoat), Temper = Temper.Find(settings.SecondTemper) }); else home.RemoveSecond();
            foreach (var i in second) i.Visible = v;
            trayChanged();
        });
        second.Add(Choice("Окрас второй кошки", coats, () => settings.SecondCoat, id =>
        {
            settings.SecondCoat = id;
            if (home.Second is Cat c) c.Coat = Coat.Find(id);
        }));
        second.Add(Choice("Характер второй кошки", tempers, () => settings.SecondTemper, id =>
        {
            settings.SecondTemper = id;
            if (home.Second is Cat c) c.Temper = Temper.Find(id);
        }));
        second.Add(NameItem("Имя второй кошки", () => settings.SecondName, v => settings.SecondName = v, () => home.Second));
        foreach (var i in second) i.Visible = settings.SecondCat;
        Choice("Размер", new[] { ("Маленькая", 0.9), ("Средняя", 1.3), ("Большая", 1.9) }, () => settings.Size,
            v => { settings.Size = v; home.SetSize(v); });
        Choice("Звук", new[] { ("Выключен", 0.0), ("Тихо", 0.08), ("Средне", 0.25), ("Громко", 0.6) }, () => settings.Volume,
            v => { settings.Volume = v; sounds.Volume = v; sounds.Play(CatSound.Meow); });
        menu.Items.Add(new Forms.ToolStripSeparator());

        Toggle("Охотиться на курсор", settings.HuntCursor, v => home.HuntCursor = settings.HuntCursor = v);
        Toggle("Запрыгивать на окна", settings.ClimbWindows, v => home.ClimbWindows = settings.ClimbWindows = v);
        Toggle("Клубок", settings.Ball, v => home.HasBall = settings.Ball = v);
        bowl = Toggle("Миска", settings.Bowl, v => home.SetBowl(settings.Bowl = v, settings.BowlX));
        Toggle("Коробка", settings.Box, v => home.SetBox(settings.Box = v, settings.BoxX));
        Toggle("Играть с иконками", settings.PlayWithIcons, v => icons.Enabled = settings.PlayWithIcons = v);
        menu.Items.Add(new Forms.ToolStripSeparator());

        bool ChooseTown()
        {
            if (TownDialog.Ask() is not Town t) return false;
            home.Scene.Town = settings.Town = t;
            return true;
        }

        // The living wallpaper and what to show in it
        var look = new System.Collections.Generic.List<Forms.ToolStripMenuItem>();
        Toggle("Живые обои", settings.Backdrop, v =>
        {
            home.HasBackdrop = settings.Backdrop = v;
            foreach (var i in look) i.Visible = v;
        });
        look.Add(Choice("Время года", new[] { ("По календарю", Season.Auto), ("Зима", Season.Winter), ("Весна", Season.Spring), ("Лето", Season.Summer), ("Осень", Season.Autumn) },
            () => settings.Season, v => home.Scene.SeasonChoice = settings.Season = v));
        look.Add(Choice("Время суток", new[] { ("Настоящее", DayPart.Auto), ("Рассвет", DayPart.Dawn), ("День", DayPart.Day), ("Закат", DayPart.Dusk), ("Ночь", DayPart.Night) },
            () => settings.DayPart, v => home.Scene.DayChoice = settings.DayPart = v));
        look.Add(Choice("Погода", new[] { ("Настоящая", Weather.Real), ("Меняется сама", Weather.Auto), ("Ясно", Weather.Clear), ("Облачно", Weather.Cloudy), ("Снег или дождь", Weather.Wet) },
            () => settings.Weather, v =>
            {
                if (v == Weather.Real && settings.Town is null && !ChooseTown()) return;
                home.Scene.WeatherChoice = settings.Weather = v;
            }));
        var town = new Forms.ToolStripMenuItem("Город…", null, (_, _) =>
        {
            if (!ChooseTown()) return;
            home.Scene.WeatherChoice = settings.Weather = Weather.Real;
            settings.Save();
        });
        menu.Items.Add(town);
        look.Add(town);
        var salute = new Forms.ToolStripMenuItem("Салют", null, (_, _) => home.Scene.Salute());
        menu.Items.Add(salute);
        look.Add(salute);
        look.Add((Forms.ToolStripMenuItem)house);
        foreach (var i in look) i.Visible = settings.Backdrop;
        menu.Items.Add(new Forms.ToolStripSeparator());

        var start = new Forms.ToolStripMenuItem("Запускать вместе с Windows", null, (_, _) => autostart.Enabled = !autostart.Enabled);
        menu.Items.Add(start);
        var birthday = new Forms.ToolStripMenuItem("День рождения…", null, (_, _) =>
        {
            var date = settings.Birthday;
            if (!BirthdayDialog.Ask(ref date)) return;
            home.Scene.Birthday = settings.Birthday = date;
            settings.Save();
        });
        menu.Items.Add(birthday);
        var hide = menu.Items.Add("Спрятать", null, (_, _) => home.HiddenByUser = !home.HiddenByUser);
        menu.Items.Add("Выход", null, (_, _) => exit());

        menu.Opening += (_, _) =>
        {
            house.Text = home.Cats.All(q => q.State == CatState.Home) ? "Позвать из домика" : "Отправить в домик";
            birthday.Text = settings.Birthday is { } d ? $"День рождения: {BirthdayDialog.Words(d)}" : "День рождения…";
            sleep.Text = home.Cats.All(q => q.Asleep) ? "Разбудить" : "Уложить спать";
            start.Checked = autostart.Enabled;
            town.Text = settings.Town is not Town t ? "Город…" : home.Weather.For(t) is WeatherReport r ? $"Город: {t.Name}, {r.Words}" : $"Город: {t.Name}";
            hide.Text = home.HiddenByUser ? "Показать" : "Спрятать";
        };
        return menu;
    }
}
