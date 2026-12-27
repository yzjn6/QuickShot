using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace QuickShot
{
    internal static class ElementProbe
    {
        // One outstanding provider call across all overlays, even if a provider hangs.
        static int busy;
        internal static Task<List<Rectangle>> Start(IntPtr handle, Rectangle clip, Point point)
        {
            if (Interlocked.CompareExchange(ref busy,1,0)!=0) return null;
            return Task.Run(delegate {
                try { return Read(handle,clip,point); }
                catch (Exception) { return new List<Rectangle>(); }
                finally { Interlocked.Exchange(ref busy,0); }
            });
        }

        static List<Rectangle> Read(IntPtr handle, Rectangle clip, Point point)
        {
            var result=new List<Rectangle>();
            // FromPoint would hit the capture overlay. Walk only the underlying HWND.
            var node=AutomationElement.FromHandle(handle);
            var request=new CacheRequest { TreeScope=TreeScope.Element, TreeFilter=Automation.RawViewCondition };
            request.Add(AutomationElement.BoundingRectangleProperty);
            request.Add(AutomationElement.IsOffscreenProperty);
            var walker=TreeWalker.RawViewWalker;
            var clock=Stopwatch.StartNew();
            int remaining=160;
            for (int depth=0;depth<24 && clock.ElapsedMilliseconds<1600;depth++)
            {
                var child=walker.GetFirstChild(node,request);
                for (;child!=null;child=walker.GetNextSibling(child,request))
                {
                    if (--remaining<0 || clock.ElapsedMilliseconds>=1600) return result;
                    var b=child.Cached.BoundingRectangle;
                    if (b.IsEmpty || !b.Contains(point.X,point.Y) || child.Cached.IsOffscreen) continue;
                    var box=Rectangle.Intersect(clip,Rectangle.FromLTRB((int)Math.Floor(b.Left),
                        (int)Math.Floor(b.Top),(int)Math.Ceiling(b.Right),(int)Math.Ceiling(b.Bottom)));
                    if (box.Width<5 || box.Height<5 || !box.Contains(point)) continue;
                    if (box!=clip) result.Add(box);
                    clip=box;
                    break;
                }
                if (child==null) break;
                node=child;
            }
            return result;
        }
    }

    internal sealed partial class CaptureForm
    {
        readonly System.Windows.Forms.Timer probeTimer=new System.Windows.Forms.Timer { Interval=90 };
        Task<List<Rectangle>> pendingProbe;
        WindowTargets.Target probeTarget;
        Point probePoint;
        readonly Stopwatch probeAge=new Stopwatch();
        readonly List<Rectangle> elementLevels=new List<Rectangle>();
        bool levelPicked;

        void PollElements()
        {
            if (_selected || GestureBusy || selectingMask!=SelectionMode.Rectangle || !Visible) return;
            if ((ModifierKeys&Keys.Alt)!=0)
            {
                if (!_candidate.IsEmpty) { _candidate=Rectangle.Empty; activeTarget=probeTarget=null; Invalidate(); }
                return;
            }
            if (activeTarget==null) { _candidate=WindowAt(_curPt); if(activeTarget==null)return; Invalidate(); }
            if (probeTarget!=activeTarget || probePoint!=_curPt)
            {
                probeTarget=activeTarget;
                probePoint=_curPt;
                elementLevels.Clear();
                pendingProbe=null;
                probeAge.Restart();
                return;
            }
            if (pendingProbe==null)
            {
                if (probeAge.ElapsedMilliseconds<65) return;
                IntPtr deepest;
                var native=activeTarget.Levels(probePoint,out deepest);
                pendingProbe=ElementProbe.Start(deepest,native[native.Count-1],probePoint);
                return;
            }
            if (!pendingProbe.IsCompleted || probeAge.ElapsedMilliseconds>1900 || elementLevels.Count!=0) return;
            var levels=activeTarget.Levels(probePoint);
            foreach (var box in pendingProbe.Result)
                if (!levels.Contains(box)) levels.Add(box);
            levels.Sort((a,b)=>((long)b.Width*b.Height).CompareTo((long)a.Width*a.Height));
            elementLevels.AddRange(levels);
            if (!levelPicked && probeAge.ElapsedMilliseconds<450 && levels.Count>1)
            {
                _candidate=chosenLevel=levels[levels.Count-1];
                Invalidate();
            }
        }

        void RefreshCandidates()
        {
            var targets=WindowTargets.Snapshot(_vs);
            targets.RemoveAll(t=>t.Handle==Handle);
            _windows.Clear();
            _windows.AddRange(targets);
            activeTarget=probeTarget=null;
            elementLevels.Clear();
            _candidate=WindowAt(_curPt);
            PollElements();
            Invalidate();
        }
    }
}
