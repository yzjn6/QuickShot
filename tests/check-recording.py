import pathlib, subprocess, sys, tempfile
tool, test = sys.argv[1:]
with tempfile.TemporaryDirectory(prefix="QuickShot_Live_") as folder:
    subprocess.run([test,tool,folder],check=True,timeout=35)
    path, = pathlib.Path(folder).glob("QuickShot_*.mp4")
    frames=subprocess.check_output([tool,"-v","error","-i",str(path),"-pix_fmt","rgb24","-f","rawvideo","-"],timeout=10)
    stride=402*252*3
    assert len(frames)%stride==0 and len(frames)>=60*stride, len(frames)
    for idx, expected in [(1,(100,149,237)),(-2,(46,139,87))]:
        pos=idx*stride+3*(120*402+200)
        sample=frames[pos:pos+3]
        assert max(abs(a-b) for a,b in zip(sample,expected))<12, list(sample)
    print("decoded 402x252 padded output, both region colors verified",len(frames)//stride,"frames")
