using MOZA;
using UnityEngine;
using UnityEngine.UI;

namespace Nook
{
    // One illustrated sheet for the pickup HUD and the pause-menu handbook.
    internal static class EquipmentGuide
    {
        internal enum Tool { Winch, Suction }
        internal static readonly Vector2 Size = new(570, 338);
        private static readonly Color Green = new(.17f, .32f, .28f);
        private static readonly Color Paper = new(1f, .96f, .87f);
        private static readonly Color Gold = new(1f, .76f, .38f);
        private static readonly Color Rule = new(.86f, .78f, .65f);

        internal static RectTransform Draw(Transform parent, InputMapper input, Tool tool, Text caption = null)
        {
            bool suction = tool == Tool.Suction;
            bool throttle = !suction && input.GuideUsesThrottle();
            bool stand = input.Source == InputSource.Stand;
            var sheet = Rect("Equipment guide", parent, 0, 0, Size.x, Size.y);
            var heading = Panel("Heading", sheet, 0, 0, Size.x, 52, Green);
            Panel("Accent", heading, 0, 0, 6, 52, Gold);
            Label(heading, suction ? "Присоска" : "Гарпун и лебёдка", 20, 0, 334, 52, 27, Paper, TextAnchor.MiddleLeft);
            Label(heading, suction ? "MOZA" : throttle ? "TWCS" : "T.16000M", 355, 0, 195, 52, 21, Gold, TextAnchor.MiddleRight);

            var drawing = Rect("Device", sheet, 9, 60, 216, 216);
            Picture(drawing, suction ? "Wheel" : throttle ? "Throttle" : "Joystick");
            // Marker coordinates use the 216 x 216 design grid of the device drawings.
            drawing.localScale = Vector3.one * (200f / 216f);
            Label(sheet, "Стенд", 216, 59, 85, 32, 18, Green);
            Label(sheet, "Действие", 311, 59, 157, 32, 18, Green, TextAnchor.MiddleLeft);
            Label(sheet, "ПК", 474, 59, 81, 32, 18, Green);

            if (suction)
            {
                Row(0, "SuctionToggle", "Вкл. / выкл.");
                Panel("Rule", sheet, 216, 147, 337, 2, Rule);
                Label(sheet, "Шкала заряда справа", 216, 156, 330, 34, 21, Green, TextAnchor.MiddleLeft);
                Label(sheet, "Выключи присоску на ровной поверхности, чтобы быстрее восстановить заряд.", 216, 186, 337, 76,
                    20, MenuView.Ink, TextAnchor.MiddleLeft, FontStyle.Normal);
            }
            else
            {
                Row(0, "WinchAim", "Прицелиться");
                Row(1, "WinchFireOrReturn", "Зацепить / снять");
                Row(2, "WinchRetract", "Намотать трос");
                Row(3, "WinchPayOut", "Размотать трос");
            }
            Panel("Rule", sheet, 18, 267, 534, 2, MenuView.Wood);
            string tip = suction
                ? "Включи её перед подъёмом. Прижмись к стене колёсами и отпусти крюк после сцепления."
                : "Выстрели в опору. Для подъёма удерживай кнопку намотки, для спуска — размотки.";
            if (caption)
            {
                caption.text = tip;
                caption.rectTransform.offsetMin = new Vector2(18, 6);
                caption.rectTransform.offsetMax = new Vector2(-18, -273);
                Fit(caption, 21);
            }
            else Label(sheet, tip, 18, 273, 534, 59, 21, MenuView.Ink, TextAnchor.MiddleLeft, FontStyle.Normal);
            return sheet;

            void Row(int index, string action, string effect)
            {
                int y = 93 + 43 * index;
                var binding = input.GetBindingAction(InputSource.Stand, action);
                int number = input.StandButton(binding);
                string device;
                if (action == "WinchAim") device = input.StandAimLabel();
                else if (number == 0) device = input.GetBindingLabel(binding, 0);
                else if (suction)
                {
                    device = MarkWheel(drawing, (MozaButton)number);
                }
                else
                {
                    bool fromThrottle = input.GuideUsesThrottle(number);
                    device = fromThrottle == throttle ? number.ToString() : (fromThrottle ? "TWCS " : "T.16000M ") + number;
                    if (!fromThrottle && !throttle) MarkStick(drawing, number);
                }

                Key(sheet, "Stand " + action, device, 216, y, 85, stand);
                Label(sheet, effect, 311, y, 160, 37, 20, MenuView.Ink, TextAnchor.MiddleLeft, FontStyle.Normal);
                Key(sheet, "PC " + action, DesktopLabel(input, action), 474, y, 81, !stand);
            }
        }

        private static string DesktopLabel(InputMapper input, string action)
        {
            var pc = input.GetBindingAction(InputSource.Debug, action);
            var path = pc.bindings[0].effectivePath;
            // Input System display names follow the OS language, letter bindings follow physical keys.
            const string keyboard = "<Keyboard>/";
            if (path != null && path.Length == keyboard.Length + 1 &&
                path.StartsWith(keyboard, System.StringComparison.OrdinalIgnoreCase))
                return path[^1].ToString().ToUpperInvariant();
            return path switch
            {
                "<Mouse>/delta" => "Мышь",
                "<Mouse>/leftButton" => "ЛКМ",
                "<Mouse>/rightButton" => "ПКМ",
                "<Mouse>/middleButton" => "СКМ",
                _ => input.GetBindingLabel(pc, 0)
            };
        }

        private static void Key(Transform sheet, string name, string value, int x, int y, int width, bool active)
        {
            var key = Panel(name, sheet, x, y, width, 36, active ? Green : Paper);
            Label(key, value, 2, 0, width - 4, 36, 20, active ? Paper : Green);
        }

        private static void MarkStick(RectTransform drawing, int button)
        {
            switch (button)
            {
                case 1: Pin(drawing, "1", new(59, 59), new(22, 86)); break;
                case 2: Pin(drawing, "2", new(131, 56), new(188, 74)); break;
                case 3: Pin(drawing, "3", new(90, 38), new(35, 18)); break;
                case 4: Pin(drawing, "4", new(125, 29), new(175, 18)); break;
            }
        }

        private static string MarkWheel(RectTransform drawing, MozaButton button)
        {
            Vector2 point = button switch
            {
                MozaButton.X => new(143, 114),
                MozaButton.Y => new(154, 103),
                MozaButton.A => new(154, 125),
                MozaButton.B => new(165, 114),
                MozaButton.DpadUp => new(61, 108),
                MozaButton.DpadDown => new(61, 121),
                MozaButton.DpadLeft => new(55, 114),
                MozaButton.DpadRight => new(68, 114),
                MozaButton.LeftPaddle => new(43, 82),
                MozaButton.RightPaddle => new(173, 82),
                MozaButton.N => new(57, 96),
                MozaButton.Wip => new(68, 92),
                MozaButton.FL => new(83, 99),
                MozaButton.P => new(159, 96),
                MozaButton.Box => new(148, 92),
                MozaButton.PL => new(133, 99),
                MozaButton.Radio => new(76, 148),
                MozaButton.Cam => new(55, 133),
                MozaButton.R => new(161, 133),
                MozaButton.Start => new(140, 148),
                MozaButton.S1 => new(101, 146),
                MozaButton.S2 => new(115, 146),
                MozaButton.Home => new(108, 156),
                MozaButton.Menu => new(108, 165),
                _ => default
            };
            string value = button.ToString().ToUpperInvariant();
            if (point == default || value.Length > 5) value = ((int)button).ToString();
            if (point != default)
            {
                var badge = new Vector2(point.x < 108 ? 80 : 136, point.y > 130 ? 177 : 54);
                Pin(drawing, value, point, badge);
            }
            return value;
        }

        private static void Pin(RectTransform drawing, string value, Vector2 target, Vector2 badge)
        {
            var delta = badge - target;
            var line = Panel("Leader", drawing, target.x, target.y, delta.magnitude, 3, Gold);
            line.pivot = new Vector2(0, .5f);
            line.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-delta.y, delta.x) * Mathf.Rad2Deg);
            var dot = Rect("Contact", drawing, target.x - 6, target.y - 6, 12, 12);
            Picture(dot, "Marker");
            int width = value.Length > 2 ? 68 : 36;
            var pin = Rect("Button " + value, drawing, badge.x - width / 2f, badge.y - 18, width, 36);
            if (width == 36) Picture(pin, "Marker");
            else Panel("Key", pin, 0, 4, width, 28, Gold);
            Label(pin, value, 0, 0, width, 36, value.Length > 2 ? 16 : 22, MenuView.Ink);
        }

        private static RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
        {
            var child = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            child.gameObject.layer = parent.gameObject.layer;
            child.SetParent(parent, false);
            child.anchorMin = child.anchorMax = child.pivot = Vector2.up;
            child.anchoredPosition = new Vector2(x, -y);
            child.sizeDelta = new Vector2(width, height);
            return child;
        }

        private static RectTransform Panel(string name, Transform parent, float x, float y, float w, float h, Color fill)
        {
            var rect = Rect(name, parent, x, y, w, h);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = fill;
            image.raycastTarget = false;
            return rect;
        }

        private static void Picture(RectTransform parent, string texture)
        {
            var image = parent.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            image.texture = Resources.Load<Texture2D>("Controls/" + texture);
        }

        private static void Label(Transform parent, string value, int x, int y, int w, int h, int size, Color color,
            TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Bold)
        {
            var text = Rect(value, parent, x, y, w, h).gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.raycastTarget = false;
            text.text = value;
            text.alignment = align;
            text.fontStyle = style;
            text.color = color;
            Fit(text, size);
        }

        private static void Fit(Text text, int size)
        {
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 13;
            text.fontSize = text.resizeTextMaxSize = Mathf.RoundToInt(size * PlayerOptions.Current.textSize);
        }
    }
}
