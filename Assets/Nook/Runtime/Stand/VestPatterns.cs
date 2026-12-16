using System;
using System.Text;
using UnityEngine;

namespace Nook
{
    internal enum VestCue
    {
        Accelerate, Brake, Rough, Collision, Landing, Shot, Catch, Reel, Release, Suction, Seal, LowBattery
    }

    // Player path coordinates let the Air map each point to the nearest physical motor.
    internal static class VestPatterns
    {
        [Flags]
        internal enum Zone
        {
            Chest = 1, Belly = 2, Shoulders = 4, Back = 8,
            Front = Chest | Belly, Rear = Shoulders | Back, Upper = Chest | Shoulders, Lower = Belly | Back
        }

        internal readonly struct Pulse
        {
            internal readonly int Delay, Duration, Strength;
            internal readonly Zone Area;
            internal Pulse(int delay, int duration, int strength, Zone area)
            {
                Delay = delay;
                Duration = duration;
                Strength = strength;
                Area = area;
            }
        }

        internal readonly struct Pattern
        {
            internal readonly string Name;
            internal readonly int Priority;
            internal readonly Pulse[] Beats;

            internal Pattern(string name, int priority, params Pulse[] beats)
            {
                Name = name;
                Priority = priority;
                Beats = beats;
            }
        }

        internal static readonly Pattern[] All =
        {
            new("Разгон", 1, new Pulse(0, 100, 34, Zone.Back), new Pulse(110, 150, 54, Zone.Shoulders)),
            new("Торможение", 2, new Pulse(0, 160, 62, Zone.Chest)),
            new("Неровности", 0, new Pulse(0, 65, 30, Zone.Belly), new Pulse(100, 65, 24, Zone.Back)),
            new("Столкновение", 4, new Pulse(0, 145, 90, Zone.Front)),
            new("Приземление", 4, new Pulse(0, 120, 84, Zone.Lower), new Pulse(125, 100, 46, Zone.Upper)),
            new("Выстрел", 3, new Pulse(0, 80, 60, Zone.Chest)),
            new("Зацеп", 3, new Pulse(0, 80, 60, Zone.Chest), new Pulse(160, 95, 70, Zone.Shoulders)),
            new("Натяжение", 1, new Pulse(0, 80, 42, Zone.Upper), new Pulse(125, 80, 42, Zone.Upper)),
            new("Отцепление", 3, new Pulse(0, 85, 46, Zone.Shoulders), new Pulse(105, 70, 26, Zone.Back)),
            new("Присоска", 3, new Pulse(0, 95, 36, Zone.Belly), new Pulse(110, 150, 52, Zone.Rear)),
            new("Сцепление", 3, new Pulse(0, 190, 56, Zone.Lower)),
            new("Мало заряда", 4, new Pulse(0, 80, 48, Zone.Belly), new Pulse(170, 80, 48, Zone.Belly),
                new Pulse(340, 80, 48, Zone.Belly))
        };

        internal const string Stop = "{\"Submit\":[{\"type\":\"turnOff\",\"key\":\"NookFront\"},{\"type\":\"turnOff\",\"key\":\"NookBack\"}]}";

        internal static string Frame(Pulse beat, float gain, Vector3 hit)
        {
            int strength = Mathf.RoundToInt(beat.Strength * Mathf.Clamp01(gain));
            if (strength <= 0) return null;
            var area = beat.Area;
            bool side = Mathf.Abs(hit.x) > Mathf.Abs(hit.z);
            if (side) area = Zone.Upper;
            else if (hit.z < 0f) area = Zone.Rear;
            var json = new StringBuilder(512).Append("{\"Submit\":[");
            bool first = true;
            Panel("Front", Zone.Chest, Zone.Belly);
            Panel("Back", Zone.Shoulders, Zone.Back);
            return json.Append("]}").ToString();

            void Panel(string panel, Zone upper, Zone lower)
            {
                if ((area & (upper | lower)) == 0) return;
                if (!first) json.Append(',');
                first = false;
                json.Append("{\"type\":\"frame\",\"key\":\"Nook").Append(panel)
                    .Append("\",\"Frame\":{\"position\":\"Vest").Append(panel)
                    .Append("\",\"durationMillis\":").Append(beat.Duration).Append(",\"pathPoints\":[");
                bool comma = false;
                if ((area & upper) != 0) Row("0.22");
                if ((area & lower) != 0) Row("0.78");
                json.Append("]}}");

                void Row(string y)
                {
                    if (!side || hit.x < 0f) Point("0.18", y);
                    if (!side || hit.x > 0f) Point("0.82", y);
                }

                void Point(string x, string y)
                {
                    if (comma) json.Append(',');
                    comma = true;
                    json.Append("{\"x\":").Append(x).Append(",\"y\":").Append(y)
                        .Append(",\"motorCount\":1,\"intensity\":").Append(strength).Append('}');
                }
            }
        }
    }
}
