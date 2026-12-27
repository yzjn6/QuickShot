using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Windows.Forms;

namespace QuickShot
{
    [DataContract]
    internal sealed class GestureOptions
    {
        [DataMember] internal bool Enabled;
        [DataMember] internal int Modifier;
        [DataMember] internal int Button;
        [DataMember] internal int[] Directions=new[]{1,0,0,0,0,0};
        internal static readonly string[] Labels={"截图","全部屏幕","活动窗口","上次区域","剪贴板贴图","恢复贴图"};
        internal static readonly Keys[] Modifiers={Keys.ControlKey,Keys.ShiftKey,Keys.Menu};
        internal static readonly Keys[] Buttons={Keys.MButton,Keys.XButton1,Keys.XButton2};

        internal void Validate()
        {
            if(Modifier<0 || Modifier>=Modifiers.Length || Button<0 || Button>=Buttons.Length ||
                Directions==null || Directions.Length!=Labels.Length)throw new InvalidDataException("手势配置无效。");
            int used=0;
            foreach(int d in Directions)
            {
                if(d==0)continue;
                if(d<1 || d>4 || (used&(1<<d))!=0)throw new InvalidDataException("同一方向只能分配一个动作。");
                used|=1<<d;
            }
            if(Enabled && used==0)throw new InvalidDataException("请选择至少一个方向。");
        }
    }

    internal sealed class GestureTracker
    {
        bool ready,tracking;
        Point start;
        long time;

        internal void Reset() { ready=tracking=false; }

        internal int Sample(bool pressed,bool modifier,Point point,long now)
        {
            if(!pressed)
            {
                ready=true;
                bool valid=tracking && modifier && now-time<=1800;
                tracking=false;
                if(!valid)return 0;
                int x=point.X-start.X,y=point.Y-start.Y;
                if(Math.Max(Math.Abs(x),Math.Abs(y))<64)return 0;
                if(Math.Abs(x)>=2*Math.Abs(y))return x>0?2:4;
                if(Math.Abs(y)>=2*Math.Abs(x))return y>0?3:1;
                return 0;
            }
            if(ready)
            {
                ready=false;
                tracking=modifier;
                start=point;
                time=now;
            }
            if(!modifier || now-time>1800)tracking=false;
            return 0;
        }
    }

    internal sealed class GestureService : IDisposable
    {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        readonly Timer timer=new Timer { Interval=24 };
        readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        readonly string folder;
        readonly Action[] actions;
        readonly Func<bool> available;
        GestureTracker tracker=new GestureTracker();
        GestureOptions options=new GestureOptions();
        internal readonly ToolStripMenuItem Toggle=new ToolStripMenuItem("停用鼠标手势");
        internal bool Enabled { get { return timer.Enabled; } }

        internal GestureService(string path,Action[] commands,Func<bool> canRun)
        {
            folder=path;
            actions=commands;
            available=canRun;
            timer.Tick+=delegate {
                if(!available()) { tracker.Reset(); return; }
                bool pressed=(GetAsyncKeyState((int)GestureOptions.Buttons[options.Button])&0x8000)!=0;
                bool modifier=(GetAsyncKeyState((int)GestureOptions.Modifiers[options.Modifier])&0x8000)!=0;
                Dispatch(pressed,modifier,modifier?Cursor.Position:Point.Empty,clock.ElapsedMilliseconds);
            };
            Toggle.Click+=delegate {
                timer.Stop();
                Toggle.Visible=false;
                options.Enabled=false;
                try { Apply(options); }
                catch(Exception ex) { MessageBox.Show("本次运行已停用，无法保存。"+ex.Message,"鼠标手势"); }
            };
            try { Configure(UserSettings.Read(folder).Gestures??new GestureOptions()); }
            catch(IOException) { Configure(new GestureOptions()); }
            catch(UnauthorizedAccessException) { Configure(new GestureOptions()); }
            catch(InvalidDataException) { Configure(new GestureOptions()); }
        }

        internal void Dispatch(bool pressed,bool modifier,Point point,long now)
        {
            if(!Enabled)return;
            int direction=tracker.Sample(pressed,modifier,point,now);
            if(direction==0)return;
            int index=Array.IndexOf(options.Directions,direction);
            if(index>=0 && available())actions[index]();
        }

        void Configure(GestureOptions next)
        {
            next.Validate();
            timer.Stop();
            tracker=new GestureTracker();
            options=next;
            Toggle.Visible=timer.Enabled=next.Enabled;
        }

        internal void Apply(GestureOptions next)
        {
            next.Validate();
            UserSettings.Update(folder,s=>s.Gestures=next);
            Configure(next);
        }

        internal void Settings()
        {
            using(var form=new Form { Text="鼠标手势",ClientSize=new Size(452,420),
                AutoScaleMode=AutoScaleMode.Dpi,StartPosition=FormStartPosition.CenterScreen,
                FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false })
            {
                var enabled=new CheckBox { Text="启用全局鼠标手势",AutoSize=true,Left=16,Top=15 };
                var modifier=Choice(18,50,new[]{"Ctrl","Shift","Alt"});
                var button=Choice(212,50,new[]{"中键","侧键 1","侧键 2"});
                form.Controls.AddRange(new Control[]{enabled,modifier,button,new Label { Left=16,Top=84,
                    Width=420,Height=42,Text="按住修饰键和鼠标按钮，沿一个方向拖动至少 64 像素后松开按钮。其他应用仍会收到鼠标操作。" }});
                var choices=new ComboBox[GestureOptions.Labels.Length];
                for(int i=0;i<choices.Length;i++)
                {
                    int y=125+i*34;
                    choices[i]=Choice(212,y,new[]{"未绑定","↑ 上","→ 右","↓ 下","← 左"});
                    form.Controls.Add(choices[i]);
                    form.Controls.Add(new Label { Text=GestureOptions.Labels[i],Left=18,Top=y+4,Width=180 });
                }
                Action<GestureOptions> load=value=>{
                    enabled.Checked=value.Enabled;
                    modifier.SelectedIndex=value.Modifier;
                    button.SelectedIndex=value.Button;
                    for(int i=0;i<choices.Length;i++)choices[i].SelectedIndex=value.Directions[i];
                };
                load(options);
                var status=new Label { Left=16,Top=332,Width=420,ForeColor=Color.Firebrick };
                var reset=new Button { Text="恢复默认",Left=16,Top=370,Width=100 };
                var apply=new Button { Text="应用",Left=242,Top=370 };
                var cancel=new Button { Text="取消",Left=332,Top=370,DialogResult=DialogResult.Cancel };
                form.Controls.AddRange(new Control[]{status,reset,apply,cancel});
                reset.Click+=delegate { load(new GestureOptions()); };
                apply.Click+=delegate {
                    try
                    {
                        Apply(new GestureOptions { Enabled=enabled.Checked,Modifier=modifier.SelectedIndex,
                            Button=button.SelectedIndex,Directions=Array.ConvertAll(choices,c=>c.SelectedIndex) });
                        form.Close();
                    }
                    catch(Exception ex) { status.Text=ex.Message; }
                };
                form.CancelButton=cancel;
                form.ShowDialog();
            }
        }

        static ComboBox Choice(int left,int top,string[] labels)
        {
            var control=new ComboBox { Left=left,Top=top,Width=168,DropDownStyle=ComboBoxStyle.DropDownList };
            control.Items.AddRange(labels);
            return control;
        }
        public void Dispose() { timer.Dispose(); Toggle.Dispose(); }
    }
}
