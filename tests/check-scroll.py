from PIL import Image, ImageChops

with Image.open("_local_/long-vertical.png") as vertical, Image.open("_local_/long-horizontal.png") as horizontal:
    assert vertical.size == (92, 37402)
    assert horizontal.size == (37402, 92)
    vertical.load()
    horizontal.load()
    for i in range(37402):
        marker = (i * 89 % 256, i // 256 % 256, i * 157 % 251)
        expected = (70, 130, 180) if i < 24 else (47, 79, 79) if i >= 37402 - 24 else marker
        assert vertical.getpixel((5, i)) == (*expected, 255), i
        assert horizontal.getpixel((i, 5)) == (*expected, 255), i
    diff = ImageChops.difference(vertical, horizontal.transpose(Image.Transpose.TRANSPOSE))
    assert all(high == 0 for low, high in diff.getextrema())
    print("37402 rows and columns independently decoded, full RGBA transpose exact")
