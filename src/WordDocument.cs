using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace QuickShot
{
    // Export the editable Markdown subset emitted by DocumentMarkdown. Never resolve outside links.
    internal sealed class WordDocument
    {
        const string W="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        const string R="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Drawing="http://schemas.openxmlformats.org/drawingml/2006/";
        const string Content="application/vnd.openxmlformats-officedocument.wordprocessingml.";
        readonly DocumentPictures assets;
        readonly Dictionary<string,string> embedded=new Dictionary<string,string>();
        Package package;
        PackagePart document;
        XmlWriter w;
        int drawing;

        internal WordDocument(DocumentPictures pictures) { assets=pictures; }

        PackagePart Part(string name,string type)
        {
            return package.CreatePart(new Uri("/word/"+name,UriKind.Relative),type,CompressionOption.Normal);
        }

        static XmlWriter Writer(PackagePart part)
        {
            return XmlWriter.Create(part.GetStream(FileMode.Create,FileAccess.Write),
                new XmlWriterSettings { CloseOutput=true, Encoding=new UTF8Encoding(false) });
        }

        internal void Save(string path,string text)
        {
            using(package=Package.Open(path,FileMode.CreateNew,FileAccess.ReadWrite))
            {
                document=Part("document.xml",Content+"document.main+xml");
                package.CreateRelationship(document.Uri,TargetMode.Internal,R+"/officeDocument");
                var styles=Part("styles.xml",Content+"styles+xml");
                document.CreateRelationship(styles.Uri,TargetMode.Internal,R+"/styles");
                using(var style=Writer(styles))
                {
                    style.WriteStartElement("w","styles",W);
                    for(int level=1;level<=2;level++)
                    {
                        style.WriteRaw("<w:style w:type='paragraph' w:styleId='Heading"+level+"'>"+
                            "<w:name w:val='heading "+level+"'/><w:qFormat/><w:pPr><w:keepNext/>"+
                            "<w:outlineLvl w:val='"+(level-1)+"'/></w:pPr><w:rPr><w:b/><w:sz w:val='"+
                            (level==1?36:30)+"'/></w:rPr></w:style>");
                    }
                    style.WriteEndElement();
                }
                using(w=Writer(document))
                {
                    w.WriteStartElement("w","document",W);
                    w.WriteAttributeString("xmlns","r",null,R);
                    w.WriteAttributeString("xmlns","a",null,Drawing+"main");
                    w.WriteAttributeString("xmlns","pic",null,Drawing+"picture");
                    w.WriteAttributeString("xmlns","wp",null,Drawing+"wordprocessingDrawing");
                    w.WriteStartElement("w","body",W);
                    var lines=text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
                    for(int i=0;i<lines.Length;i++)
                    {
                        string line=lines[i];
                        if(line.Length==0)continue;
                        if(i+1<lines.Length && line.StartsWith("|") && line.EndsWith("|") &&
                           Regex.IsMatch(lines[i+1],@"^\|(?:\s*:?-{3,}:?\s*\|)+$"))
                        {
                            var rows=new List<List<string>> { Cells(line) };
                            i++;
                            while(i+1<lines.Length && lines[i+1].Length>1 &&
                                lines[i+1].StartsWith("|") && lines[i+1].EndsWith("|"))rows.Add(Cells(lines[++i]));
                            Table(rows);
                        }
                        else
                        {
                            int level=line.StartsWith("# ")?1:line.StartsWith("## ")?2:0;
                            Paragraph(level>0?line.Substring(level+1):line,level);
                        }
                    }
                    w.WriteRaw("<w:sectPr><w:pgSz w:w='11906' w:h='16838'/><w:pgMar w:top='1440' w:bottom='1440' "+
                        "w:left='1440' w:right='1440' w:header='720' w:footer='720' w:gutter='0'/></w:sectPr>");
                    w.WriteEndElement();
                    w.WriteEndElement();
                }
            }
        }

        static List<string> Cells(string line)
        {
            var result=new List<string>();
            int start=1;
            for(int i=1;i<line.Length;i++)
            {
                if(line[i]=='\\' && i+1<line.Length-1) { i++; continue; }
                if(line[i]!='|')continue;
                result.Add(line.Substring(start,i-start).Trim());
                start=i+1;
            }
            return result;
        }

        void Table(List<List<string>> rows)
        {
            int columns=1;
            foreach(var row in rows)columns=Math.Max(columns,row.Count);
            if(columns>63)throw new InvalidDataException("Word 表格最多支持 63 列，请用 XLSX 导出。");
            w.WriteStartElement("w","tbl",W);
            w.WriteRaw("<w:tblPr><w:tblW w:w='5000' w:type='pct'/><w:tblBorders>");
            foreach(string side in new[]{"top","left","bottom","right","insideH","insideV"})
                w.WriteRaw("<w:"+side+" w:val='single' w:sz='4' w:color='B8C6D9'/>");
            w.WriteRaw("</w:tblBorders></w:tblPr><w:tblGrid>");
            for(int c=0;c<columns;c++)w.WriteRaw("<w:gridCol w:w='"+(9000/columns)+"'/>");
            w.WriteRaw("</w:tblGrid>");
            foreach(var row in rows)
            {
                w.WriteStartElement("w","tr",W);
                for(int c=0;c<columns;c++)
                {
                    w.WriteStartElement("w","tc",W);
                    Paragraph(c<row.Count?row[c]:"",0);
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }
            w.WriteEndElement();
            w.WriteRaw("<w:p/>");
        }

        void Paragraph(string text,int level)
        {
            w.WriteStartElement("w","p",W);
            if(level!=0)w.WriteRaw("<w:pPr><w:pStyle w:val='Heading"+level+"'/></w:pPr>");
            int offset=0;
            foreach(Match m in Regex.Matches(text,@"!\[[^\]\r\n]*\]\[(img-[0-9a-f]{10})\]|<br>"))
            {
                string id=m.Groups[1].Value;
                if(id.Length>0 && !assets.pictures.ContainsKey(id))continue;
                Run(text.Substring(offset,m.Index-offset));
                if(id.Length==0)w.WriteRaw("<w:r><w:br/></w:r>");
                else Picture(id);
                offset=m.Index+m.Length;
            }
            Run(text.Substring(offset));
            w.WriteEndElement();
        }

        void Run(string text)
        {
            if(text.Length==0)return;
            w.WriteStartElement("w","r",W);
            w.WriteStartElement("w","t",W);
            w.WriteAttributeString("xml","space","http://www.w3.org/XML/1998/namespace","preserve");
            w.WriteString(Regex.Replace(text,@"\\([\\`*_{}\[\]()#+.!|~-])", "$1")
                .Replace("&lt;","<").Replace("&gt;",">").Replace("&amp;","&"));
            w.WriteEndElement();
            w.WriteEndElement();
        }

        void Picture(string id)
        {
            string rel;
            if(!embedded.TryGetValue(id,out rel))
            {
                var part=Part("media/"+id+".png","image/png");
                var data=assets.pictures[id];
                using(var stream=part.GetStream(FileMode.Create,FileAccess.Write))stream.Write(data,0,data.Length);
                rel=document.CreateRelationship(part.Uri,TargetMode.Internal,R+"/image").Id;
                embedded.Add(id,rel);
            }
            var box=assets.Boxes[id];
            double factor=Math.Min(9525,Math.Min(5700000.0/box.Width,8400000.0/box.Height));
            string size=" cx='"+(long)(box.Width*factor)+"' cy='"+(long)(box.Height*factor)+"'";
            w.WriteRaw("<w:r><w:drawing><wp:inline><wp:extent"+size+"/><wp:docPr id='"+(++drawing)+
                "' name='Image "+drawing+"'/><a:graphic><a:graphicData uri='"+Drawing+"picture'><pic:pic>"+
                "<pic:nvPicPr><pic:cNvPr id='0' name='Image'/><pic:cNvPicPr/></pic:nvPicPr>"+
                "<pic:blipFill><a:blip r:embed='"+rel+"'/><a:stretch><a:fillRect/></a:stretch></pic:blipFill>"+
                "<pic:spPr><a:xfrm><a:off x='0' y='0'/><a:ext"+size+"/></a:xfrm>"+
                "<a:prstGeom prst='rect'><a:avLst/></a:prstGeom></pic:spPr></pic:pic>"+
                "</a:graphicData></a:graphic></wp:inline></w:drawing></w:r>");
        }
    }
}
