using System;
using System.Drawing;
using System.Reflection;

internal static class ProjectTests {
    static void Check(bool ok, string message) {
        if (!ok) throw new Exception(message);
    }

    static void ActivationNeedsConsecutiveFrames() {
        var state = new SlotState();
        state.MarkSent(10);
        foreach (var frame in new[] { Appearance.Active, Appearance.Unknown, Appearance.Active }) {
            Check(state.UpdateCycle(frame) == null && state.Latched, "Ativacao prematura");
        }
        Check(state.UpdateCycle(Appearance.Active) != null && !state.Latched, "Ativacao sem confirmacao");
        Check(state.UpdateCycle(Appearance.Active) == null, "Confirmacao duplicada");
    }

    static void RecoveryNeedsCooldownAndStableReady() {
        var state = new SlotState();
        state.MarkSent(20);
        foreach (var frame in new[] {
            Appearance.Cooldown, Appearance.Ready, Appearance.Ready, Appearance.Ready,
            Appearance.Cooldown, Appearance.Cooldown, Appearance.Ready, Appearance.Ready,
            Appearance.Unknown, Appearance.Ready, Appearance.Ready
        }) {
            Check(state.UpdateCycle(frame) == null && state.Latched, "Recarga liberada cedo demais");
        }
        Check(state.UpdateCycle(Appearance.Ready) != null && !state.Latched, "Recarga sem liberacao");
        state.MarkSent(30);
        for (int i = 0; i < 3; i++)
            Check(state.UpdateCycle(Appearance.Ready) == null && state.Latched, "Recarga anterior reutilizada");
    }

    static void InterruptedObservationCancelsPendingPress() {
        var state = new SlotState();
        state.MarkSent(40);
        state.UpdateCycle(Appearance.Active);
        state.PressDue = 50;
        state.ReadyFrames = 2;
        state.BreakObservation();
        Check(state.PressDue == 0 && state.ReadyFrames == 0, "Pressionamento pendente apos interrupcao");
        Check(state.UpdateCycle(Appearance.Active) == null && state.Latched, "Confirmou com quadros separados");
    }

    // Render the synthetic five-slot reference at the standard HUD position.
    static Bitmap MakeFrame() {
        var frame = new Bitmap(540, 265);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("items.png"))
        using (var items = new Bitmap(stream))
        using (var g = Graphics.FromImage(frame)) {
            g.Clear(Color.Black);
            g.DrawImageUnscaled(items, 281, 157);
        }
        return frame;
    }

    static void LocateAndLoseBelt() {
        var hud = new DetectorHud();
        using (var frame = MakeFrame())
        using (var empty = new Bitmap(80, 60)) {
            Check(hud.Locate(frame) && hud.Visible(frame), "Barra ausente no quadro de referencia");
            Check(hud.BeltBounds(frame.Size) == new Rectangle(281, 157, 212, 107), "Recorte incorreto");
            Check(!hud.Locate(empty) && !hud.Located, "Localizacao antiga mantida");
            Check(hud.BeltBounds(empty.Size).IsEmpty, "Recorte disponivel sem barra");
            Check(hud.Locate(frame), "Barra nao foi reencontrada");
        }
    }

    static void ItemsFollowSlotsAndRejectDuplicates() {
        var hud = new DetectorHud();
        using (var frame = MakeFrame()) {
            Check(hud.Locate(frame), "Barra ausente");
            Check(hud.FindItem(frame, 0) == 1 && hud.FindItem(frame, 1) == 2, "Slots iniciais incorretos");
            var source = new Rectangle(281 + 42, 157 + 38, 42, 40);
            using (var copy = frame.Clone(source, frame.PixelFormat))
            using (var g = Graphics.FromImage(frame))
                g.DrawImageUnscaled(copy, source.X + 3 * 42, source.Y);
            Check(hud.FindItem(frame, 0) == -1, "Item duplicado aceito");
            using (var g = Graphics.FromImage(frame)) g.FillRectangle(Brushes.Black, source);
            Check(hud.FindItem(frame, 0) == 4, "Item movido nao encontrado no quinto slot");
            Check(hud.FindItem(frame, 1) == 2, "Movimento alterou a tincture B");
        }
    }

    static void ReadAllAppearances() {
        var hud = new DetectorHud();
        using (var frame = MakeFrame()) {
            Check(hud.Locate(frame), "Barra ausente");
            var rim = new Rectangle(332, 172, 34, 14);
            using (var g = Graphics.FromImage(frame)) g.FillRectangle(Brushes.Black, rim);
            Check(hud.Read(frame, 1) == Appearance.Ready, "Slot pronto nao reconhecido");
            using (var g = Graphics.FromImage(frame)) g.FillRectangle(Brushes.Gray, rim);
            Check(hud.Read(frame, 1) == Appearance.Unknown, "Borda inconclusiva aceita");
            using (var g = Graphics.FromImage(frame)) g.FillRectangle(Brushes.DarkOrange, rim);
            Check(hud.Read(frame, 1) == Appearance.Active, "Slot ativo nao reconhecido");
            frame.SetPixel(335, 259, Color.Gold);
            Check(hud.Read(frame, 1) == Appearance.Cooldown, "Faixa de recarga ignorada");
        }
    }

    static void ReadyWithVariableBackgroundUnderBelt() {
        var hud = new DetectorHud();
        using (var frame = MakeFrame()) {
            Check(hud.Locate(frame), "Barra ausente");
            using (var g = Graphics.FromImage(frame))
            using (var background = new SolidBrush(Color.FromArgb(146, 118, 78))) {
                g.FillRectangle(Brushes.Black, 332, 172, 34, 14);
                g.FillRectangle(Brushes.Black, 374, 172, 34, 14);
                g.FillRectangle(background, 334, 258, 5, 2);
                g.FillRectangle(Brushes.Gray, 334, 260, 8, 1);
            }
            Check(hud.Read(frame, 1) == Appearance.Ready, "Fundo do HUD impediu a leitura do slot 2");
            Check(hud.Read(frame, 2) == Appearance.Ready, "Slot 3 deveria estar pronto");
            frame.SetPixel(339, 258, Color.Gray);
            frame.SetPixel(340, 258, Color.Gray);
            Check(hud.Read(frame, 1) == Appearance.Unknown, "Faixa sem evidência suficiente aceita");
            frame.SetPixel(335, 259, Color.Gold);
            Check(hud.Read(frame, 1) == Appearance.Cooldown, "Recarga ignorada fora da amostra escura");
        }
    }

    static void ReadReadyInFifthSlot() {
        var hud = new DetectorHud();
        using (var frame = MakeFrame()) {
            Check(hud.Locate(frame), "Barra ausente");
            using (var g = Graphics.FromImage(frame)) {
                g.FillRectangle(Brushes.Black, 458, 172, 34, 14);
                g.FillRectangle(Brushes.Gray, 458, 258, 8, 2);
                g.FillRectangle(Brushes.Black, 466, 258, 3, 2);
            }
            Check(hud.Read(frame, 4) == Appearance.Ready, "Quinto slot pronto nao reconhecido");
            using (var g = Graphics.FromImage(frame)) {
                g.FillRectangle(Brushes.Gray, 466, 259, 3, 1);
                g.FillRectangle(Brushes.Black, 466, 257, 3, 1);
            }
            Check(hud.Read(frame, 4) == Appearance.Ready, "Faixa deslocada um pixel no quinto slot");
            frame.SetPixel(467, 257, Color.Gold);
            Check(hud.Read(frame, 4) == Appearance.Cooldown, "Recarga do quinto slot ignorada");
        }
    }

    public static int Main() {
        Action[] tests = {
            ActivationNeedsConsecutiveFrames, RecoveryNeedsCooldownAndStableReady,
            InterruptedObservationCancelsPendingPress, LocateAndLoseBelt,
            ItemsFollowSlotsAndRejectDuplicates, ReadAllAppearances, ReadyWithVariableBackgroundUnderBelt, ReadReadyInFifthSlot
        };
        int failures = 0;
        foreach (var test in tests) {
            try {
                test();
                Console.WriteLine("OK    " + test.Method.Name);
            } catch (Exception e) {
                failures++;
                Console.Error.WriteLine("FALHA " + test.Method.Name + " - " + e);
            }
        }
        Console.WriteLine("{0}/{1} passaram.", tests.Length - failures, tests.Length);
        return failures == 0 ? 0 : 1;
    }
}
