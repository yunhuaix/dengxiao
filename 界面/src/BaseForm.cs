using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace KbSkin
{
    /// <summary>
    /// Reflection bridge to the original (unmodified) MainForm instance.
    /// We never reference the original assembly at compile time: it is internal
    /// and it is loaded from the embedded resource at runtime.
    /// </summary>
    internal sealed class BaseForm
    {
        public readonly Form Form;
        private readonly Type type;
        private readonly Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>();
        private readonly Dictionary<string, MethodInfo> methods = new Dictionary<string, MethodInfo>();

        public BaseForm(bool startHidden)
        {
            Assembly asm = Original.Loaded;
            type = asm.GetType("MechrevoKeyboardLighting.MainForm", true);
            Form = (Form)Activator.CreateInstance(
                type,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new object[] { startHidden },
                null);
        }

        private object Field(string name)
        {
            FieldInfo f;
            if (!fields.TryGetValue(name, out f))
            {
                f = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (f == null) throw new MissingFieldException(type.FullName, name);
                fields[name] = f;
            }
            return f.GetValue(Form);
        }

        private MethodInfo Method(string name)
        {
            MethodInfo m;
            if (!methods.TryGetValue(name, out m))
            {
                m = type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (m == null) throw new MissingMethodException(type.FullName, name);
                methods[name] = m;
            }
            return m;
        }

        public void Call(string name)
        {
            Method(name).Invoke(Form, null);
        }

        public void Call(string name, params object[] args)
        {
            Method(name).Invoke(Form, args);
        }

        public Label Status { get { return (Label)Field("statusLabel"); } }
        public ComboBox Mode { get { return (ComboBox)Field("modeBox"); } }
        public ComboBox Direction { get { return (ComboBox)Field("directionBox"); } }
        public TrackBar Bright { get { return (TrackBar)Field("brightnessBar"); } }
        public TrackBar Fps { get { return (TrackBar)Field("speedBar"); } }
        public TrackBar Speed { get { return (TrackBar)Field("animationSpeedBar"); } }
        public Label SpeedCaption { get { return (Label)Field("animationSpeedCaptionLabel"); } }
        public Label BrightText { get { return (Label)Field("brightnessValueLabel"); } }
        public Label FpsText { get { return (Label)Field("speedValueLabel"); } }
        public Label SpeedText { get { return (Label)Field("animationSpeedValueLabel"); } }
        public Button ColorButton { get { return (Button)Field("colorButton"); } }
        public Button StartButton { get { return (Button)Field("startButton"); } }
        public Button StopButton { get { return (Button)Field("stopButton"); } }
        public Button IsolateButton { get { return (Button)Field("isolateButton"); } }
        public Button RestoreButton { get { return (Button)Field("restoreButton"); } }
        public ComboBox Sleep { get { return (ComboBox)Field("sleepBox"); } }
        public ComboBox Takeover { get { return (ComboBox)Field("takeoverModeBox"); } }
        public CheckBox AutoStart { get { return (CheckBox)Field("autoStartBox"); } }
        public TextBox DelayBox { get { return (TextBox)Field("autoStartDelayBox"); } }
        public ToolStripMenuItem SmoothStartupItem { get { return (ToolStripMenuItem)Field("traySmoothStartupItem"); } }
        public ToolStripMenuItem LastFrameItem { get { return (ToolStripMenuItem)Field("trayLastFrameItem"); } }
        public NotifyIcon Tray { get { return (NotifyIcon)Field("trayIcon"); } }

        public string[] Items(ComboBox box)
        {
            string[] result = new string[box.Items.Count];
            for (int i = 0; i < box.Items.Count; i++)
            {
                object item = box.Items[i];
                result[i] = item == null ? string.Empty : item.ToString();
            }
            return result;
        }

        public void ChooseColor()
        {
            Call("ChooseColor", null, EventArgs.Empty);
        }
    }
}
