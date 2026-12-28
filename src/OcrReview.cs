using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class OcrWindow
    {
        sealed class Candidate
        {
            internal int Start,Length;
            internal Rectangle Box;
        }
        readonly List<Candidate> uncertain=new List<Candidate>();
        string previousText="";
        Button review;

        void RefreshReview()
        {
            review.Visible=uncertain.Count>0;
            review.Text="核对 "+uncertain.Count;
            preview.Invalidate();
        }

        void FindCandidates()
        {
            uncertain.Clear();
            previousText=output.Text;
            int offset=0;
            foreach (var row in displayed)
            {
                int index=0;
                foreach (var part in row.Words)
                {
                    int at=row.Text.IndexOf(part.Text,index,StringComparison.Ordinal);
                    if (at<0) continue;
                    if (part.Confidence.HasValue && part.Confidence.Value<.8 &&
                        !string.IsNullOrWhiteSpace(part.Text))
                        uncertain.Add(new Candidate { Start=offset+at,Length=part.Text.Length,Box=part.Bounds });
                    index=at+part.Text.Length;
                }
                offset+=row.Text.Length+1;
            }
            RefreshReview();
        }

        void TextEdited(object sender,EventArgs e)
        {
            synchronized=false;
            if (uncertain.Count==0) return;
            string updated=output.Text;
            int same=0,tail=0;
            while (same<previousText.Length && same<updated.Length && previousText[same]==updated[same]) same++;
            while (tail<previousText.Length-same && tail<updated.Length-same &&
                previousText[previousText.Length-tail-1]==updated[updated.Length-tail-1]) tail++;
            for (int i=uncertain.Count-1;i>=0;i--)
            {
                var item=uncertain[i];
                if (item.Start+item.Length<=same) continue;
                if (item.Start>=previousText.Length-tail) item.Start+=updated.Length-previousText.Length;
                else uncertain.RemoveAt(i);
            }
            previousText=updated;
            RefreshReview();
        }

        void NextCandidate()
        {
            if (uncertain.Count==0) return;
            int after=output.SelectionStart+output.SelectionLength;
            var target=uncertain.Find(c=>c.Start>=after) ?? uncertain[0];
            output.Select(target.Start,target.Length);
            output.ScrollToCaret();
            output.Focus();
        }

        bool HighlightCandidate(Graphics graphics)
        {
            var selected=uncertain.Find(c=>c.Start==output.SelectionStart && c.Length==output.SelectionLength);
            if (selected==null) return false;
            RectangleF box=Box(selected.Box);
            box.Inflate(2,2);
            using (var pen=new Pen(Color.DarkOrange,2)) graphics.DrawRectangle(pen,box.X,box.Y,box.Width,box.Height);
            return true;
        }
    }
}
