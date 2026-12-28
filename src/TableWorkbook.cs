using System;
using System.IO;
using System.IO.Packaging;
using System.Text;
using System.Xml;

namespace QuickShot
{
    internal sealed partial class TableWindow
    {
        const string SheetNs="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string RelNs="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string TypePrefix="application/vnd.openxmlformats-officedocument.spreadsheetml.";

        static XmlWriter Writer(PackagePart part)
        {
            return XmlWriter.Create(part.GetStream(FileMode.Create,FileAccess.Write),
                new XmlWriterSettings { CloseOutput=true,Encoding=new UTF8Encoding(false) });
        }

        internal void Xlsx(Stream stream)
        {
            using(var package=Package.Open(stream,FileMode.Create,FileAccess.ReadWrite))
            {
                var book=package.CreatePart(new Uri("/xl/workbook.xml",UriKind.Relative),
                    TypePrefix+"sheet.main+xml",CompressionOption.Normal);
                package.CreateRelationship(book.Uri,TargetMode.Internal,RelNs+"/officeDocument","rId1");
                Store();
                using(var w=Writer(book))
                {
                    w.WriteStartElement("workbook",SheetNs);
                    w.WriteStartElement("sheets",SheetNs);
                    for(int n=1;n<=sheets.Count;n++)
                    {
                        w.WriteStartElement("sheet",SheetNs);
                        w.WriteAttributeString("name",sheets.Count==1?"识别表格":"表格 "+n);
                        w.WriteAttributeString("sheetId",n.ToString());
                        w.WriteAttributeString("r","id",RelNs,"rId"+n);
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                    w.WriteEndElement();
                }
                for(int n=1;n<=sheets.Count;n++)
                {
                    string path="worksheets/sheet"+n+".xml";
                    var sheet=package.CreatePart(new Uri("/xl/"+path,UriKind.Relative),
                        TypePrefix+"worksheet+xml",CompressionOption.Normal);
                    book.CreateRelationship(new Uri(path,UriKind.Relative),TargetMode.Internal,RelNs+"/worksheet","rId"+n);
                    WriteSheet(sheet,sheets[n-1]);
                }
            }
        }

        static void WriteSheet(PackagePart sheet,TableLayout table)
        {
            using(var w=Writer(sheet))
            {
                w.WriteStartElement("worksheet",SheetNs);
                w.WriteStartElement("cols",SheetNs);
                w.WriteStartElement("col",SheetNs);
                w.WriteAttributeString("min","1");
                w.WriteAttributeString("max",table.Columns.ToString());
                w.WriteAttributeString("width","24");
                w.WriteAttributeString("customWidth","1");
                w.WriteEndElement();
                w.WriteEndElement();
                w.WriteStartElement("sheetData",SheetNs);
                for(int row=0;row<table.Rows;row++)
                {
                    w.WriteStartElement("row",SheetNs);
                    w.WriteAttributeString("r",(row+1).ToString());
                    for(int col=0;col<table.Columns;col++)
                    {
                        var value=Convert.ToString(table.Values[row,col]);
                        if(value.Length==0)continue;
                        string address=Column(col)+(row+1);
                        if(value.Length>32767)throw new InvalidDataException(address+" 超过 Excel 单元格长度限制。");
                        w.WriteStartElement("c",SheetNs);
                        w.WriteAttributeString("r",address);
                        // Keep identifiers, large numbers and untrusted formula-like text literal.
                        w.WriteAttributeString("t","inlineStr");
                        w.WriteStartElement("is",SheetNs);
                        w.WriteStartElement("t",SheetNs);
                        w.WriteAttributeString("xml","space","http://www.w3.org/XML/1998/namespace","preserve");
                        w.WriteString(value);
                        w.WriteEndElement();
                        w.WriteEndElement();
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
                w.WriteEndElement();
                if(table.Merges.Count!=0)
                {
                    w.WriteStartElement("mergeCells",SheetNs);
                    w.WriteAttributeString("count",table.Merges.Count.ToString());
                    foreach(var span in table.Merges)
                    {
                        w.WriteStartElement("mergeCell",SheetNs);
                        w.WriteAttributeString("ref",Column(span.X)+(span.Y+1)+":"+Column(span.Right-1)+span.Bottom);
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }
        }
    }
}
