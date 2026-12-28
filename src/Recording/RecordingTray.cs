using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class RecordingControl
    {
        internal bool HideDuringCapture;
        CaptureKey pauseKey,stopKey;
        NotifyIcon recordingTray;
        ContextMenuStrip recordingMenu;
        string shortcuts;

        void PlaceControls()
        {
            try { Location=ScrollWindow.FindSpace(area,Size); }
            catch (InvalidOperationException)
            {
                HideDuringCapture=true;
                var work=Screen.FromRectangle(area).WorkingArea;
                Location=new Point(work.Left+Math.Max(0,(work.Width-Width)/2),work.Top+Math.Max(0,(work.Height-Height)/2));
            }
        }

        void PrepareTray()
        {
            if (recordingTray!=null) return;
            pauseKey=new CaptureKey(folder,PauseFromTray);
            stopKey=new CaptureKey(folder,StopFromTray);
            bool pause=pauseKey.Apply(Keys.Control|Keys.Alt|Keys.F9,false)==null;
            bool finish=stopKey.Apply(Keys.Control|Keys.Alt|Keys.F10,false)==null;
            shortcuts=(pause?"Ctrl+Alt+F9 暂停":"托盘暂停")+"   "+(finish?"Ctrl+Alt+F10 停止":"托盘停止");
            recordingMenu=new ContextMenuStrip();
            var toggle=recordingMenu.Items.Add("暂停录制",null,delegate { PauseFromTray(); });
            var end=recordingMenu.Items.Add("停止录制",null,delegate { StopFromTray(); });
            recordingMenu.Opening+=delegate {
                toggle.Enabled=!busy && session!=null;
                toggle.Text=session!=null && !session.Running ? "继续录制" : "暂停录制";
                end.Enabled=!busy;
            };
            recordingTray=new NotifyIcon { Icon=SystemIcons.Application,Text="QuickShot · "+shortcuts,
                ContextMenuStrip=recordingMenu,Visible=true };
            recordingTray.DoubleClick+=delegate { PauseFromTray(); };
            status.Text=shortcuts;
        }

        internal void PauseFromTray()
        {
            if (busy || done || session==null || IsDisposed) return;
            if (session.Running) FinishPart(false,null);
            else Resume();
        }

        internal void StopFromTray()
        {
            if (busy || done || IsDisposed) return;
            if (session==null) Close();
            else FinishPart(true,null);
        }

        void ReleaseTray()
        {
            if (pauseKey!=null) { pauseKey.Dispose(); pauseKey=null; }
            if (stopKey!=null) { stopKey.Dispose(); stopKey=null; }
            if (recordingTray!=null) { recordingTray.Visible=false; recordingTray.Dispose(); recordingTray=null; }
            if (recordingMenu!=null) { recordingMenu.Dispose(); recordingMenu=null; }
        }
    }
}
