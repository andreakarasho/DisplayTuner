using System.Windows.Input;
using DisplayTuner;

static class StateTests
{
    public static void Run(Action<string, bool> check)
    {
        // Profili
        var settings = new AppSettings { Profiles = [new(@"C:\Giochi\Uno.EXE", "Bosco"), new("due.exe", "Vivido")] };
        var bosco = settings.Presets.Find(p => p.Name == "Bosco")!.Settings;
        var vivido = settings.Presets.Find(p => p.Name == "Vivido")!.Settings;
        var mine = new ColorSettings { Gamma = 1.3 };
        var session = new Session(new() { ["a"] = mine });
        string[] ids = ["a", "b"];

        check("nessun gioco: nessun cambio", !session.Update(new HashSet<string> { "altro" }, settings, ids));
        check("gioco aperto: preset su tutti gli schermi", session.Update(new HashSet<string> { "uno" }, settings, ids)
            && session["a"] == bosco && session["b"] == bosco);
        session["a"] = new() { Gamma = 3 };
        check("durante il gioco si salva lo stato precedente", session.Persistent["a"] == mine);
        check("passaggio diretto a un altro gioco", session.Update(new HashSet<string> { "due" }, settings, ids) && session["a"] == vivido);
        check("gioco chiuso: torna lo stato di prima", session.Update(new HashSet<string>(), settings, ids)
            && session["a"] == mine && session["b"].Gamma == 1 && session.Active == null);

        // Salvataggio
        var folder = Directory.CreateTempSubdirectory("DisplayTuner").FullName;
        var path = Path.Combine(folder, "settings.json");
        var hotkey = new Hotkey(ModifierKeys.Control | ModifierKeys.Alt, Key.F5);
        settings.Presets[0] = settings.Presets[0] with { Hotkey = hotkey };
        settings.Presets.Add(new("Curva", new() { Curve = [new(0, 0), new(0.5, 0.7), new(1, 1)], Filter = ColorFilter.Tritanopia, Sharpness = 40 }));
        settings.Monitors["a"] = mine;
        settings.Save(path);
        var loaded = AppSettings.Load(path);
        check("salva e rilegge", loaded.Presets[0].Hotkey == hotkey && loaded.Monitors["a"].Gamma == 1.3 && loaded.Profiles.Count == 2
            && loaded.Presets[^1].Settings is { Filter: ColorFilter.Tritanopia, Sharpness: 40, Curve: [_, { Y: 0.7 }, _] });

        File.WriteAllText(path, "{ rotto");
        check("file corrotto: riparte e lo conserva", AppSettings.Load(path).Presets.Count > 0 && File.Exists(path + ".bad"));
        File.WriteAllText(path, """{"Monitors":{"a":null},"Presets":[null,{"Name":"x","Settings":{"Gamma":99,"Curve":null}}],"Profiles":null,"EyeCare":null}""");
        loaded = AppSettings.Load(path);
        check("valori nulli o assurdi corretti", loaded.Presets is [{ Settings.Gamma: 4 }] && loaded.Monitors.Count == 0 && loaded.Profiles.Count == 0);

        JsonFile.Save(path, new Preset("x", new(), hotkey));
        check("importa con nome libero e senza scorciatoia", loaded.Import(path) is { Name: "x (2)", Hotkey: null });

        // Recupero dopo un crash: gli originali vengono dal file, non dallo schermo
        var recovery = Path.Combine(folder, "recovery.json");
        var before = new DisplayController(recovery);
        before.Refresh();
        if (before.Displays is [var first, ..])
        {
            var marked = ColorMath.IdentityRamp();
            marked[128] -= 257;
            JsonFile.Save(recovery, new Dictionary<string, OriginalState> { [first.Id] = first.Original with { Ramp = marked } });
            var after = new DisplayController(recovery);
            after.Refresh();
            check("dopo un crash usa gli originali su disco", after.Displays[0].Original.Ramp.SequenceEqual(marked));
        }

        // Lingua
        settings.Language = Language.English;
        settings.Save(path);
        check("la lingua scelta viene salvata", AppSettings.Load(path).Language == Language.English);
        var text = new Text("Applica", "Apply");
        var notified = 0;
        text.PropertyChanged += (_, _) => notified++;
        Lang.Choice = Language.English;
        check("inglese: testi e preset predefiniti", text.Value == "Apply" && notified == 1 && new AppSettings().Presets[0].Name == "Neutral"
            && new Hotkey(ModifierKeys.Shift, Key.F5).ToString() == "Shift + F5");
        Lang.Choice = Language.System;
        var culture = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new("it-IT");
        var italian = text.Value;
        System.Globalization.CultureInfo.CurrentUICulture = new("fr-FR");
        check("automatica: italiano se Windows è in italiano, altrimenti inglese", italian == "Applica" && text.Value == "Apply");
        System.Globalization.CultureInfo.CurrentUICulture = culture;
        Lang.Choice = Language.Italian;

        // Scorciatoie
        check("lettera senza Ctrl/Alt rifiutata", !new Hotkey(ModifierKeys.Shift, Key.A).IsValid && new Hotkey(0, Key.F8).IsValid
            && new Hotkey(0, Key.None, MouseButton.XButton1).IsValid && !new Hotkey(0, Key.None, MouseButton.Left).IsValid);
        check("testo della scorciatoia", hotkey.ToString() == "Ctrl + Alt + F5");
        Directory.Delete(folder, true);
    }
}

/// <summary>Prova sullo schermo vero: `dotnet run -- hw`. Cambia l'immagine per circa due secondi e la ripristina.</summary>
static class Hardware
{
    public static void Run(Action<string, bool> check)
    {
        var recovery = Path.Combine(Path.GetTempPath(), "DisplayTuner.hw.json");
        var controller = new DisplayController(recovery);
        controller.Refresh();
        controller.ProbeSharpnessAsync().Wait();
        foreach (var d in controller.Displays)
        {
            Console.WriteLine($"{d}: vividezza {(d.Vibrance is { } v ? $"{v.Current} ({v.Min}..{v.Max}, base {v.Default})" : "no")}, " +
                $"matrice {(d.ColorSpace is { } m ? $"{m.Content}/{m.Monitor}" : "no")}, nitidezza {(d.MaxSharpness is { } x ? $"{d.Original.Sharpness}/{x}" : "no")}");
            var original = GammaRamp.Read(d.DeviceName)!;
            foreach (var (name, s) in new (string, ColorSettings)[]
            {
                ("gamma 1.3", new() { Gamma = 1.3 }), ("gamma 2.5", new() { Gamma = 2.5 }), ("gamma 4", new() { Gamma = 4 }),
                ("caldo 3400K", new() { Temperature = 3400 }), ("luminosità -100", new() { Brightness = -100, Exposure = -100 }),
            })
            {
                var share = controller.Apply(d, s, new());
                Console.WriteLine($"  {name}: applicato {share:P0}, rampa cambiata: {!GammaRamp.Read(d.DeviceName)!.SequenceEqual(original)}");
                Thread.Sleep(200);
            }
            if (d.Vibrance is { } range)
            {
                controller.Apply(d, new() { Vibrance = 50 }, new());
                check("vividezza scritta e riletta", Nvidia.ReadVibrance(d.DeviceName)!.Value.Current == d.VibranceLevel && d.VibranceLevel > range.Current);
                Thread.Sleep(200);
            }
            if (d.ColorSpace != null)
                foreach (var f in Enum.GetValues<ColorFilter>().Skip(1))
                {
                    controller.Apply(d, new() { Filter = f }, new());
                    check($"filtro {f} accettato dal driver", d.Filter == f && Nvidia.ReadColorSpace(d.DeviceName) is { UseMatrix1: 1 });
                    Thread.Sleep(200);
                }
            controller.RestoreAll();
            check("rampa ripristinata", GammaRamp.Read(d.DeviceName)!.SequenceEqual(original));
            check("vividezza ripristinata", Nvidia.ReadVibrance(d.DeviceName)?.Current == d.Vibrance?.Current);
            check("matrice ripristinata", Nvidia.ReadColorSpace(d.DeviceName)?.Monitor == d.ColorSpace?.Monitor);
        }
        check("file di recupero rimosso", !File.Exists(recovery));
    }
}
