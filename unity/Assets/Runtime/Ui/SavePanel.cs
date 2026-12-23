using System;
using Cantine.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cantine.Ui
{
    /// Fenêtre des sauvegardes (portage de save_panel.gd) : choisir un emplacement pour sauvegarder la
    /// partie, ou une sauvegarde à reprendre. Se ferme d'un clic à côté, avec Échap ou par FERMER.
    public sealed class SavePanel
    {
        VisualElement bg;
        Action closed;

        public static SavePanel Open(VisualElement root, bool saving, Action<string> chosen, Action closed = null)
        {
            var p = new SavePanel { closed = closed };
            p.Build(root, saving, chosen);
            return p;
        }

        void Build(VisualElement root, bool saving, Action<string> chosen)
        {
            bg = new VisualElement();
            Ui.Fill(bg);
            bg.style.backgroundColor = new Color(0, 0, 0, 0.55f);
            bg.style.alignItems = Align.Center; bg.style.justifyContent = Justify.Center;
            bg.RegisterCallback<PointerDownEvent>(e => { if (e.target == bg) Close(); });
            bg.focusable = true;
            bg.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) Close(); });
            root.Add(bg);
            var sheet = Ui.Paper(26);
            sheet.style.width = 900;
            sheet.pickingMode = PickingMode.Position;
            bg.Add(sheet);
            sheet.Add(Ui.Label(saving ? "SAUVEGARDER LA PARTIE" : "REPRENDRE UNE PARTIE", 46, Bd.Red, true));
            var slots = SaveSlots.All();
            foreach (var key in SaveSlots.Keys)
            {
                // La reprise automatique ne s'écrit pas à la main.
                if (saving && key == "auto") continue;
                var entry = slots.Get(key) as JObj ?? new JObj();
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.marginTop = 10;
                sheet.Add(row);
                string k = key;
                var b = Ui.Sticker(SaveSlots.Title(key), key != "auto" ? Bd.Hex("2f7fe6") : Bd.Hex("7a5fc0"), 24, () => { Close(false); chosen(k); });
                b.style.width = 260; b.style.flexShrink = 0;
                b.SetEnabled(saving || entry.Count > 0);
                row.Add(b);
                var info = row.Put(Ui.Label(SaveSlots.Describe(entry), 24));
                info.style.marginLeft = 12; info.style.flexShrink = 1;
            }
            var status = sheet.Put(Ui.Label(saving ? "Clique sur un emplacement : une sauvegarde déjà là est remplacée." : "La partie reprend là où elle a été sauvegardée.", 22, Bd.Hex("3a5fb0")));
            status.style.marginTop = 10;
            var close = sheet.Put(Ui.Sticker("FERMER", Bd.Hex("6b6b6b"), 22, () => Close()));
            close.style.marginTop = 10; close.style.alignSelf = Align.FlexStart;
            bg.schedule.Execute(() => bg.Focus());
        }

        public void Close(bool notify = true)
        {
            if (bg == null) return;
            bg.RemoveFromHierarchy();
            bg = null;
            if (notify) closed?.Invoke();
        }
    }
}
