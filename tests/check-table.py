import sys
from zipfile import ZipFile
from xml.etree import ElementTree as ET

with ZipFile(sys.argv[1]) as package:
    assert package.testzip() is None
    sheet = ET.fromstring(package.read("xl/worksheets/sheet1.xml"))
    cells = {c.get("r"): c.findtext("{*}is/{*}t") for c in sheet.iter() if c.tag.endswith("}c")}
    assert cells["A1"] == "Sales\n金额" and cells["A2"] == "007"
    assert cells["A3"] == "=1+1" and cells["B3"] == '含逗号,和"引号"'
    assert sheet.find(".//{*}f") is None
    assert {m.get("ref") for m in sheet.findall(".//{*}mergeCell")} == {"A1:B1", "C2:C3"}
print("XLSX XML text, merges, leading zeros and literal formula ok")
try:
    import openpyxl
except ImportError:
    print("optional openpyxl reader unavailable")
else:
    book = openpyxl.load_workbook(sys.argv[1])
    tab = book.active
    assert tab.title == "识别表格" and tab["A3"].data_type == "s"
    assert tab["A2"].value == "007" and tab["A1"].value == "Sales\n金额"
    assert set(map(str,tab.merged_cells.ranges)) == {"A1:B1", "C2:C3"}
    book.close()
    print("openpyxl readback ok")
    book = openpyxl.load_workbook(sys.argv[1]+".multi.xlsx")
    assert book.sheetnames == ["表格 1","表格 2"]
    assert book.worksheets[0]["A1"].value == "甲"
    assert book.worksheets[1]["A1"].value == "乙"
    assert book.worksheets[1]["C2"].value == "0012"
    book.close()
    print("independent sheet edits and column split readback ok")
