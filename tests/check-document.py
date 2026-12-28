from zipfile import ZipFile
from xml.etree import ElementTree as ET
from io import BytesIO
from PIL import Image
path="_local_/document-test.docx"
with ZipFile(path) as package:
    assert package.testzip() is None
    for name in package.namelist():
        if name.endswith((".xml",".rels")):
            root=ET.fromstring(package.read(name))
            assert all(r.get("TargetMode")!="External" for r in root.iter())
    media=[n for n in package.namelist() if n.endswith(".png")]
    assert len(media)==1
    with Image.open(BytesIO(package.read(media[0]))) as im:
        assert im.size==(120,80) and im.getpixel((40,40))[:3]==(255,127,80)
try:
    from docx import Document
except ImportError:
    print("python-docx not installed, XML checks only")
else:
    doc=Document(path)
    assert doc.paragraphs[0].style.style_id=="Heading1"
    assert doc.paragraphs[0].text=="标题"
    assert len(doc.inline_shapes)==1 and len(doc.tables)==1
    assert doc.tables[0].cell(1,0).text=="A|B\n第二行"
    assert doc.tables[0].cell(1,1).text=="0012"
    assert doc.paragraphs[-1].text=="手动修订 <tag> & =1+1"
    print("DOCX editable paragraphs, title, escaped table, inline PNG and local relationships verified")
