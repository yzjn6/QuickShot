using System;
using System.Collections.Generic;
using System.Drawing;

namespace QuickShot
{
    internal sealed partial class TableWindow
    {
        internal void ChangeAxis(bool columns,bool split)
        {
            if(Grid.CurrentCell==null)return;
            int col=Grid.CurrentCell.ColumnIndex,row=Grid.CurrentCell.RowIndex;
            int at=columns?col:row;
            if(!split && at==0)throw new InvalidOperationException("请选择非首行或非首列。");
            var x=new List<int>(table.X);
            var y=new List<int>(table.Y);
            var edges=columns?x:y;
            if(split)
            {
                if(edges[at+1]-edges[at]<2)throw new InvalidOperationException("该区域太小，无法继续拆分。");
                edges.Insert(at+1,(edges[at]+edges[at+1])/2);
            }
            else edges.RemoveAt(at);
            var next=new TableLayout(x,y) { Ruled=table.Ruled };
            foreach(var span in table.Merges)
            {
                var shifted=span;
                int start=columns?span.Left:span.Top;
                int end=columns?span.Right:span.Bottom;
                if(start<=at && end>(split?at:at-1))
                    throw new InvalidOperationException("请先取消涉及该行列的合并区域。");
                if(start>at)shifted.Offset(columns?(split?1:-1):0,columns?0:(split?1:-1));
                next.Merges.Add(shifted);
            }
            for(int r=0;r<table.Rows;r++)
                for(int c=0;c<table.Columns;c++)
                {
                    int index=columns?c:r;
                    int offset=split ? (index>at?1:0) : (index>=at?-1:0);
                    int tx=columns?c+offset:c,ty=columns?r:r+offset;
                    string value=Convert.ToString(Grid[c,r].Value);
                    if(value.Length==0)continue;
                    string before=next.Values[ty,tx];
                    next.Values[ty,tx]=string.IsNullOrEmpty(before)?value:before+Environment.NewLine+value;
                }
            Grid.CurrentCell=null;
            table=next;
            Populate();
            Grid.CurrentCell=Grid[columns?at+(split?1:-1):col,columns?row:at+(split?1:-1)];
            RefreshSpans();
        }
    }
}
