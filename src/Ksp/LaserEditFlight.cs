using KSP.UI.Screens;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>LaserEdit in flight: the toolbar button and the window with only the Information tab, read-only, for
    /// the active vessel.</summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    internal sealed class LaserEditFlight : MonoBehaviour
    {
        const string TypingLock = "LaserEdit_typing_flight";

        MainWindow window;
        ApplicationLauncherButton button;
        Texture2D icon;
        bool typingLocked;
        readonly ClickBlocker blocker = new ClickBlocker();

        void Awake()
        {
            window = new MainWindow { FlightMode = true };
            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            GameEvents.onVesselChange.Add(OnVesselChange);
            GameEvents.onVesselWasModified.Add(OnVesselChange);
        }

        void Start()
        {
            if (ApplicationLauncher.Ready) AddButton();
        }

        void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            GameEvents.onVesselChange.Remove(OnVesselChange);
            GameEvents.onVesselWasModified.Remove(OnVesselChange);
            if (button != null && ApplicationLauncher.Instance != null) ApplicationLauncher.Instance.RemoveModApplication(button);
            if (icon != null) Destroy(icon);
            InputLockManager.RemoveControlLock(TypingLock);
            window.DisposeInfo();
            blocker.Destroy();
            var s = Settings.Current;
            s.WindowPos = new Vector2(window.Rect.x, window.Rect.y);
            s.Save();
        }

        void OnVesselChange(Vessel v) => window.InfoDirty = true;

        void AddButton()
        {
            if (button != null || ApplicationLauncher.Instance == null) return;
            if (icon == null) icon = Style.Icon();
            button = ApplicationLauncher.Instance.AddModApplication(() => SetVisible(true), () => SetVisible(false), null, null, null, null,
                ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.MAPVIEW, icon);
        }

        void SetVisible(bool v)
        {
            window.Visible = v;
            if (v) window.InfoDirty = true;
            if (button != null) { if (v) button.SetTrue(false); else button.SetFalse(false); }
        }

        void Update()
        {
            window.UpdateInfo();
            blocker.Cover(0, window.Rect, MainWindow.Scale, window.Visible);
            // While one of the window's fields has the keyboard, keys don't fly the ship.
            bool typing = window.Visible && window.TextFocused;
            if (typing != typingLocked)
            {
                typingLocked = typing;
                if (typing) InputLockManager.SetControlLock(ControlTypes.ALLBUTCAMERAS, TypingLock);
                else InputLockManager.RemoveControlLock(TypingLock);
            }
        }

        void OnGUI()
        {
            if (!window.Visible) return;
            var ev = Event.current;
            if (ev.type == EventType.MouseDown && !window.Contains(ev.mousePosition) && window.TextFocused) window.Blur();
            window.Draw();
        }
    }
}
