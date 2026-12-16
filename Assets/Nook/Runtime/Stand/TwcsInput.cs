using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.HID;
using UnityEngine.InputSystem.Layouts;

namespace Nook
{
    // TWCS exposes the mini-stick, throttle slider, POV and buttons as separate HID controls.
    internal sealed class TwcsInput
    {
        private const int Vendor = 0x044f;
        private const int Product = 0xb687;
        private readonly ButtonControl[] buttons = new ButtonControl[15];
        private InputDevice device;
        private Vector2Control stick;
        private AxisControl x, y;
        private float nextScan;

        internal bool Connected => device != null && device.added && device.enabled;
        internal bool HasAim => Connected && (stick != null || (x != null && y != null));
        internal bool HasButton(int number) => Connected && number > 0 && number < buttons.Length && buttons[number] != null;
        internal bool Pressed(int number) => HasButton(number) && buttons[number].isPressed;
        internal bool PressedThisFrame(int number) => HasButton(number) && buttons[number].wasPressedThisFrame;
        internal Vector2 Aim => !Connected ? Vector2.zero : stick?.ReadValue() ??
            new Vector2(x?.ReadValue() ?? 0f, y?.ReadValue() ?? 0f);

        internal void Scan()
        {
            if (Connected || Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + .25f;
            foreach (var candidate in InputSystem.devices)
            {
                if (!candidate.enabled || !IsTwcs(candidate.description)) continue;
                device = candidate;
                stick = device.TryGetChildControl<Vector2Control>("stick");
                x = device.TryGetChildControl<AxisControl>("x");
                y = device.TryGetChildControl<AxisControl>("y");
                buttons[1] = device.TryGetChildControl<ButtonControl>("button1") ??
                    device.TryGetChildControl<ButtonControl>("trigger");
                for (int i = 2; i < buttons.Length; i++)
                    buttons[i] = device.TryGetChildControl<ButtonControl>($"button{i}");
                return;
            }
        }

        internal static bool IsTwcs(InputDeviceDescription description)
        {
            if (description.product?.IndexOf("TWCS", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (description.interfaceName != "HID" || string.IsNullOrEmpty(description.capabilities)) return false;
            try
            {
                var hid = HID.HIDDeviceDescriptor.FromJson(description.capabilities);
                return hid.vendorId == Vendor && hid.productId == Product;
            }
            catch (ArgumentException) { return false; }
        }
    }
}
