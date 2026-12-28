using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class TableWindow : Form
    {
        internal readonly DataGridView Grid=new DataGridView {
            Dock=DockStyle.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
            SelectionMode=DataGridViewSelectionMode.CellSelect,RowHeadersWidth=54,
            AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.DisplayedCells };
        readonly PictureBox preview=new PictureBox { Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,
            BackColor=Color.FromArgb(38,40,44) };
        readonly FlowLayoutPanel actions=new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(4) };
        readonly Label status=new Label { Dock=DockStyle.Bottom,Height=26,TextAlign=ContentAlignment.MiddleLeft };
        TableLayout table;

        readonly List<TableLayout> sheets;
        internal readonly ComboBox Sheet=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,
            FlatStyle=FlatStyle.Flat,Width=110,AccessibleName="选择表格" };
        int active;

        internal TableWindow(Bitmap image,TableLayout layout) : this(image,new List<TableLayout>{layout}) {}

        internal TableWindow(Bitmap image,List<TableLayout> layouts)
        {
            sheets=layouts;
            table=layouts[0];
            ReaderStyle.Window(this);
            Grid.BackgroundColor=Theme.Bg;
            Grid.BorderStyle=BorderStyle.None;
            if(sheets.Count>1)
            {
                for(int i=1;i<=sheets.Count;i++)Sheet.Items.Add("表格 "+i);
                Sheet.SelectedIndex=0;
                Sheet.SelectedIndexChanged+=delegate {
                    if(Sheet.SelectedIndex==active)return;
                    if(!Grid.EndEdit()) { Sheet.SelectedIndex=active; return; }
                    Store();
                    Grid.CurrentCell=null;
                    active=Sheet.SelectedIndex;
                    table=sheets[active];
                    Populate();
                    RefreshSpans();
                };
                actions.Controls.Add(Sheet);
            }
            Text="QuickShot · 表格校正";
            Size=new Size(1080,650);
            MinimumSize=new Size(600,360);
            StartPosition=FormStartPosition.CenterParent;
            var split=new SplitContainer { Dock=DockStyle.Fill,Width=1050,SplitterDistance=500 };
            preview.Image=image;
            preview.Paint+=Highlight;
            preview.MouseClick+=Locate;
            split.Panel1.Controls.Add(preview);
            split.Panel2.Controls.Add(Grid);
            Controls.Add(split);
            Controls.Add(actions);
            Controls.Add(status);
            Grid.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
            Populate();
            Grid.CurrentCellChanged+=delegate { preview.Invalidate(); };
            Button("合并选区",Merge);
            Button("取消合并",Unmerge);
            Button("拆行",delegate { ChangeAxis(false,true); });
            Button("拆列",delegate { ChangeAxis(true,true); });
            Button("并入上行",delegate { ChangeAxis(false,false); });
            Button("并入左列",delegate { ChangeAxis(true,false); });
            Button(sheets.Count>1?"全部导出 XLSX":"导出 XLSX",delegate { Save("Excel 工作簿|*.xlsx",Xlsx); });
            Button(sheets.Count>1?"当前表 CSV":"导出 CSV",delegate { Save("CSV 文件|*.csv",Csv); });
            RefreshSpans();
        }

        void Store()
        {
            for(int r=0;r<table.Rows;r++)
                for(int c=0;c<table.Columns;c++)
                    table.Values[r,c]=Convert.ToString(Grid[c,r].Value);
            sheets[active]=table;
        }

        void Populate()
        {
            Grid.Columns.Clear();
            for(int i=0;i<table.Columns;i++)
            {
                int n=Grid.Columns.Add("c"+i,Column(i));
                Grid.Columns[n].SortMode=DataGridViewColumnSortMode.NotSortable;
            }
            Grid.RowCount=table.Rows;
            for(int r=0;r<table.Rows;r++)
            {
                Grid.Rows[r].HeaderCell.Value=(r+1).ToString();
                for(int c=0;c<table.Columns;c++)Grid[c,r].Value=table.Values[r,c];
            }
        }

        void Button(string label,Action click)
        {
            var b=new Button { Text=label,AutoSize=true };
            ReaderStyle.Action(b,label.Contains("XLSX"));
            b.Click+=delegate {
                try { if(Grid.EndEdit())click(); }
                catch(Exception ex) { status.Text=ex.Message; }
            };
            actions.Controls.Add(b);
        }

        internal static string Column(int n)
        {
            string name="";
            do { name=(char)('A'+n%26)+name; n=n/26-1; } while(n>=0);
            return name;
        }

        void RefreshSpans()
        {
            foreach(DataGridViewRow row in Grid.Rows)
                foreach(DataGridViewCell cell in row.Cells)
                {
                    cell.ReadOnly=false;
                    cell.Style.BackColor=Color.White;
                    cell.ToolTipText="";
                }
            foreach(var span in table.Merges)
                for(int y=span.Top;y<span.Bottom;y++)
                    for(int x=span.Left;x<span.Right;x++)
                    {
                        var cell=Grid[x,y];
                        cell.ReadOnly=x!=span.X || y!=span.Y;
                        cell.Style.BackColor=cell.ReadOnly ? Color.Gainsboro : Color.LightCyan;
                        cell.ToolTipText="合并至 "+Column(span.X)+(span.Y+1);
                    }
            status.Text=string.Format("{0} 行 × {1} 列，{2} 组合并。{3}",
                table.Rows,table.Columns,table.Merges.Count,table.Ruled?"灰色格归入浅蓝色格。":"已按文字间距估算，请核对。");
            preview.Invalidate();
        }

        internal void Merge()
        {
            var cells=Grid.SelectedCells;
            if(cells.Count<2)return;
            var rect=new Rectangle(cells[0].ColumnIndex,cells[0].RowIndex,1,1);
            foreach(DataGridViewCell c in cells)
                rect=Rectangle.Union(rect,new Rectangle(c.ColumnIndex,c.RowIndex,1,1));
            if(rect.Width*rect.Height!=cells.Count || table.Merges.Exists(r=>r.IntersectsWith(rect)))
                throw new InvalidOperationException("请选择连续矩形区域，并先取消已有合并。");
            var parts=new List<string>();
            for(int y=rect.Top;y<rect.Bottom;y++)
                for(int x=rect.Left;x<rect.Right;x++)
                {
                    string value=Convert.ToString(Grid[x,y].Value);
                    if(value.Length>0)parts.Add(value);
                    Grid[x,y].Value=null;
                }
            Grid[rect.Left,rect.Top].Value=string.Join(Environment.NewLine,parts);
            table.Merges.Add(rect);
            RefreshSpans();
        }

        internal void Unmerge()
        {
            if(Grid.CurrentCell==null)return;
            table.Merges.Remove(table.Span(Grid.CurrentCell.ColumnIndex,Grid.CurrentCell.RowIndex));
            RefreshSpans();
        }

        RectangleF Display(Rectangle span)
        {
            var b=table.Bounds(span);
            float scale=Math.Min((float)preview.Width/preview.Image.Width,(float)preview.Height/preview.Image.Height);
            return new RectangleF((preview.Width-preview.Image.Width*scale)/2+b.X*scale,
                (preview.Height-preview.Image.Height*scale)/2+b.Y*scale,b.Width*scale,b.Height*scale);
        }

        void Highlight(object sender,PaintEventArgs e)
        {
            if(Grid.CurrentCell==null)return;
            var rect=Display(table.Span(Grid.CurrentCell.ColumnIndex,Grid.CurrentCell.RowIndex));
            using(var pen=new Pen(Color.OrangeRed,2))e.Graphics.DrawRectangle(pen,Rectangle.Round(rect));
        }

        void Locate(object sender,MouseEventArgs e)
        {
            for(int r=0;r<table.Rows;r++)
                for(int c=0;c<table.Columns;c++)
                    if(Display(new Rectangle(c,r,1,1)).Contains(e.X,e.Y))
                    {
                        var target=table.Span(c,r);
                        Grid.CurrentCell=Grid[target.X,target.Y];
                        return;
                    }
        }

        internal void Csv(Stream output)
        {
            using(var writer=new StreamWriter(output,new UTF8Encoding(true),4096,true))
                for(int y=0;y<table.Rows;y++)
                {
                    for(int x=0;x<table.Columns;x++)
                    {
                        if(x>0)writer.Write(',');
                        string value=Convert.ToString(Grid[x,y].Value);
                        string check=value.TrimStart();
                        if(check.Length>0 && "=+-@".IndexOf(check[0])>=0 &&
                            !System.Text.RegularExpressions.Regex.IsMatch(check,@"^[+-][0-9]+(?:\.[0-9]+)?$"))
                            value="'"+value;
                        writer.Write("\""+value.Replace("\"","\"\"")+"\"");
                    }
                    writer.WriteLine();
                }
        }

        void Save(string filter,Action<Stream> write)
        {
            using(var dialog=new SaveFileDialog { Filter=filter,RestoreDirectory=true,OverwritePrompt=true })
            {
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                string temp=dialog.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
                bool exists=File.Exists(dialog.FileName);
                try
                {
                    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite))write(stream);
                    if(exists)File.Replace(temp,dialog.FileName,null); else File.Move(temp,dialog.FileName);
                    status.Text="已导出 "+Path.GetFileName(dialog.FileName);
                }
                finally { if(File.Exists(temp))File.Delete(temp); }
            }
        }
    }
}
