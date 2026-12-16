// SPEC §13. Макет меню в палитре комнаты.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Nook
{
    internal sealed class MenuView
    {
        internal static readonly Color Cream = new(.96f, .91f, .82f);
        private static readonly Color Paper = new(.99f, .95f, .87f);
        internal static readonly Color Ink = new(.12f, .21f, .19f);
        private static readonly Color Muted = new(.24f, .35f, .31f);
        private static readonly Color Accent = new(.21f, .37f, .32f);
        private static readonly Color AccentLight = new(.82f, .88f, .81f);
        internal static readonly Color Wood = new(.75f, .61f, .44f);
        private readonly Transform root;
        private readonly EventSystem events;
        private readonly Font font;
        private RectTransform panel;
        private RectTransform stack;
        private Text status;
        private Text deviceStatus;
        private Text readings;
        private GameObject prompt;
        private Selectable first;
        private readonly List<List<Selectable>> navigationRows = new();
        private Transform lastRow;

        internal Action ClickSound;

        internal MenuView(Transform root, EventSystem events)
        {
            this.root = root;
            this.events = events;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        internal void Begin(bool title, bool headset)
        {
            if (panel)
            {
                panel.parent.gameObject.SetActive(false);
                Object.Destroy(panel.parent.gameObject);
            }

            first = null;
            navigationRows.Clear();
            lastRow = null;
            prompt = null;
            status = deviceStatus = null;
            readings = null;
            var scrim = Rect("Backdrop", root);
            Fill(scrim);
            if (!headset)
            {
                var dim = scrim.gameObject.AddComponent<Image>();
                dim.color = new Color(.07f, .105f, .10f, title ? .25f : .57f);
                dim.raycastTarget = false;
            }

            panel = Rect("Paper panel", scrim);
            panel.anchorMin = panel.anchorMax = title ? new Vector2(.32f, .50f) : new Vector2(.5f, .5f);
            panel.sizeDelta = new Vector2(title ? 520f : 638f, 0f);
            var paper = panel.gameObject.AddComponent<Image>();
            paper.color = Cream;
            paper.raycastTarget = false;
            var shadow = panel.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(0f, -8f);
            shadow.effectColor = new Color(.07f, .09f, .06f, .45f);

            var group = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            group.padding = new RectOffset(34, 34, 30, 20);
            group.childForceExpandHeight = false;
            group.childForceExpandWidth = true;
            group.childControlHeight = true;
            group.childControlWidth = true;
            group.spacing = 8f;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            stack = panel;
        }

        internal void Header(string heading, string detail = null)
        {
            var name = Label(heading, stack, Ink, heading == "Nook" ? 74 : 40, FontStyle.Bold, TextAnchor.MiddleLeft);
            name.gameObject.AddComponent<LayoutElement>().minHeight = heading == "Nook" ? 90 : 58;

            var rule = Rect("Divider", stack);
            Height(rule, 2);
            rule.gameObject.AddComponent<Image>().color = Wood;
            if (!string.IsNullOrWhiteSpace(detail))
                Label(detail, stack, Muted, 22, FontStyle.Normal, TextAnchor.MiddleLeft)
                    .gameObject.AddComponent<LayoutElement>().minHeight = 39;
        }

        internal void TitleCornerNote(string caption)
        {
            var note = Label(caption, panel.parent, Cream, 19, FontStyle.Normal, TextAnchor.MiddleRight);
            var rect = note.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-3f, 2f);
            rect.sizeDelta = new Vector2(550f, 28f);
            note.gameObject.AddComponent<Shadow>().effectColor = new Color(.07f, .09f, .06f, .85f);
        }

        internal void Button(string title, Action action, bool primary = false)
        {
            var slot = Rect(title, stack);
            Height(slot, 60);
            CreateButton(slot, title, action, primary, 25);
        }

        internal void Equipment(InputMapper input, EquipmentGuide.Tool tool)
        {
            var sheet = EquipmentGuide.Draw(stack, input, tool);
            Height(sheet, EquipmentGuide.Size.y);
        }

        internal void Binding(string action, string value, Action activate)
        {
            var row = Row(action, 58);
            var label = Label(action, row.transform, Ink, 22, FontStyle.Normal, TextAnchor.MiddleLeft);
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var button = Rect(action + " binding", row.transform);
            button.gameObject.AddComponent<LayoutElement>().preferredWidth = 238;
            CreateButton(button, value, activate, false, 20);
        }

        internal void SmallButtons(params (string label, Action action)[] actions)
        {
            var row = Row("Menu actions", 48);
            foreach (var item in actions)
            {
                var button = Rect(item.label, row.transform);
                button.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                CreateButton(button, item.label, item.action, false, 20);
            }
        }

        internal void Volume(string name, float value, Action<float> onChange)
            => Range(name, value, 0f, 1f, .01f, "P0", onChange, "Volume slider");

        internal void Range(string name, float value, float min, float max, float step, string format,
            Action<float> onChange, string controlName = null)
        {
            var row = Row(name, 54);
            var label = Label(name, row.transform, Ink, 21, FontStyle.Normal, TextAnchor.MiddleLeft);
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var gauge = Rect(controlName ?? name + " slider", row.transform);
            gauge.gameObject.AddComponent<LayoutElement>().preferredWidth = 170f;
            var amount = Label(value.ToString(format), row.transform, Ink, 19, FontStyle.Normal, TextAnchor.MiddleRight);
            amount.gameObject.AddComponent<LayoutElement>().preferredWidth = 70f;

            var track = Rect("Track", gauge);
            track.anchorMin = new Vector2(0f, .39f);
            track.anchorMax = new Vector2(1f, .61f);
            track.sizeDelta = Vector2.zero;
            var trackImage = track.gameObject.AddComponent<Image>();
            trackImage.color = Wood;
            // The toy-scale world canvas needs a taller hit area than the visible rail.
            trackImage.raycastPadding = new Vector4(0f, -20f, 0f, -20f);
            var area = Rect("Handle area", gauge);
            Fill(area, 13f);
            var knob = Rect("Handle", area);
            knob.sizeDelta = new Vector2(26f, 26f);
            var knobImage = knob.gameObject.AddComponent<Image>();
            knobImage.color = Color.white;
            var slider = gauge.gameObject.AddComponent<Slider>();
            Register(slider, row.transform);
            slider.colors = new ColorBlock
            {
                normalColor = Accent, highlightedColor = AccentLight, selectedColor = Wood,
                pressedColor = Wood, disabledColor = Muted, colorMultiplier = 1f, fadeDuration = .11f
            };
            slider.targetGraphic = knobImage;
            slider.handleRect = knob;
            slider.wholeNumbers = true;
            slider.maxValue = Mathf.Round((max - min) / step);
            slider.SetValueWithoutNotify((value - min) / step);
            slider.onValueChanged.AddListener(ticks =>
            {
                float changed = Mathf.Clamp(min + ticks * step, min, max);
                amount.text = changed.ToString(format);
                onChange(changed);
            });
            Navigation nav = new() { mode = Navigation.Mode.Automatic };
            slider.navigation = nav;
        }

        internal void Footer(string caption)
        {
            status = Label(caption, stack, Muted, 17, FontStyle.Normal, TextAnchor.MiddleLeft);
            Height(status.rectTransform, 27);
        }

        internal void ShowDevices(string caption)
        {
            if (!deviceStatus)
            {
                if (string.IsNullOrEmpty(caption)) return;
                deviceStatus = Label(caption, stack, Muted, 17, FontStyle.Normal, TextAnchor.MiddleCenter);
                Height(deviceStatus.rectTransform, 27);
            }
            if (deviceStatus.text != caption) deviceStatus.text = caption;
        }

        internal void ShowReadings(string caption)
        {
            if (!readings)
            {
                readings = Label(caption, stack, Ink, 20, FontStyle.Normal, TextAnchor.MiddleLeft);
                Height(readings.rectTransform, 100);
            }
            readings.text = caption;
        }

        internal void ShowStatus(string message)
        {
            if (!status) Footer(message);
            else status.text = message;
        }

        internal void ShowPrompt(string message)
        {
            var overlay = Rect("Binding prompt", panel);
            Fill(overlay);
            overlay.SetAsLastSibling();
            overlay.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            overlay.gameObject.AddComponent<Image>().color = new Color(.10f, .19f, .17f, .96f);
            var label = Label(message, overlay, Paper, 28, FontStyle.Bold, TextAnchor.MiddleCenter);
            Fill(label.rectTransform, 20);
            label.rectTransform.offsetMin = new Vector2(20f, 85f);
            prompt = overlay.gameObject;
            events.SetSelectedGameObject(null);
        }

        internal void CancelPrompt(Action cancel)
        {
            var slot = Rect("Отменить назначение", prompt.transform);
            slot.anchorMin = slot.anchorMax = new Vector2(.5f, 0f);
            slot.anchoredPosition = new Vector2(0f, 53f);
            slot.sizeDelta = new Vector2(245f, 54f);
            CreateButton(slot, "Отменить", cancel, false, 22);
        }

        internal void SelectFirst()
        {
            for (int row = 0; row < navigationRows.Count; row++)
                for (int col = 0; col < navigationRows[row].Count; col++)
                {
                    var cells = navigationRows[row];
                    var nav = new Navigation { mode = Navigation.Mode.Explicit };
                    if (row > 0) nav.selectOnUp = navigationRows[row - 1][Mathf.Min(col, navigationRows[row - 1].Count - 1)];
                    if (row + 1 < navigationRows.Count) nav.selectOnDown = navigationRows[row + 1][Mathf.Min(col, navigationRows[row + 1].Count - 1)];
                    if (col > 0) nav.selectOnLeft = cells[col - 1];
                    if (col + 1 < cells.Count) nav.selectOnRight = cells[col + 1];
                    cells[col].navigation = nav;
                }
            if (!prompt && first) events.SetSelectedGameObject(first.gameObject);
        }

        private void Register(Selectable control, Transform row)
        {
            if (row != lastRow) { navigationRows.Add(new List<Selectable>()); lastRow = row; }
            navigationRows[^1].Add(control);
            if (!first) first = control;
        }

        private HorizontalLayoutGroup Row(string name, float height)
        {
            var row = Rect(name, stack);
            Height(row, height);
            var group = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            group.spacing = 8f;
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = true;
            group.childControlWidth = group.childControlHeight = true;
            return group;
        }

        private Button CreateButton(RectTransform slot, string title, Action onClick, bool primary, int size)
        {
            var image = slot.gameObject.AddComponent<Image>();
            var button = slot.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.colors = new ColorBlock
            {
                normalColor = primary ? Accent : Paper,
                highlightedColor = primary ? new Color(.16f, .31f, .265f) : AccentLight,
                selectedColor = primary ? new Color(.16f, .31f, .265f) : AccentLight,
                pressedColor = primary ? new Color(.12f, .24f, .2f) : Wood,
                disabledColor = Cream,
                colorMultiplier = 1f,
                fadeDuration = .11f
            };
            button.onClick.AddListener(() => { ClickSound?.Invoke(); onClick(); });
            Register(button, slot.parent == stack ? slot : slot.parent);
            var text = Label(title, slot, primary ? Paper : Ink, size, FontStyle.Bold, TextAnchor.MiddleCenter);
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 15;
            text.resizeTextMaxSize = text.fontSize;
            Fill(text.rectTransform, 6f);
            return button;
        }

        private Text Label(string value, Transform parent, Color color, int size, FontStyle style, TextAnchor align)
        {
            var text = Rect(value, parent).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = Mathf.RoundToInt(size * PlayerOptions.Current.textSize);
            text.fontStyle = style;
            text.color = color;
            text.text = value;
            text.alignment = align;
            text.raycastTarget = false;
            return text;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var child = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            child.SetParent(parent, false);
            child.gameObject.layer = parent.gameObject.layer;
            return child;
        }

        private static void Height(RectTransform target, float height) =>
            target.gameObject.AddComponent<LayoutElement>().preferredHeight = height;

        private static void Fill(RectTransform rect, float margin = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.one * margin;
            rect.offsetMax = Vector2.one * -margin;
        }
    }
}
