import pathlib, subprocess, sys, tempfile
tool, test = sys.argv[1:]
for mode in ("preview", "quick"):
  with tempfile.TemporaryDirectory(prefix="QuickShot_Live_") as folder:
    subprocess.run([test,tool,folder,mode],check=True,timeout=35)
    path, = pathlib.Path(folder).glob("QuickShot_*.mp4")
    audio=subprocess.run([tool,"-v","error","-i",str(path),"-map","0:a:0","-f","null","-"],capture_output=True,timeout=10)
    assert audio.returncode and b"matches no streams" in audio.stderr, audio.stderr
    frames=subprocess.check_output([tool,"-v","error","-i",str(path),"-pix_fmt","rgb24","-f","rawvideo","-"],timeout=10)
    stride=402*252*3
    assert len(frames)%stride==0 and len(frames)>=60*stride, len(frames)
    gold=0
    for frame in range(len(frames)//stride):
        row=frame*stride+3*(100*402+70)
        pixels=frames[row:row+183]
        if any(r>185 and g>145 and b<95 for r,g,b in zip(pixels[::3],pixels[1::3],pixels[2::3])):
            gold+=1
    assert gold>=2 if mode=="preview" else gold==0, (mode,gold)
    print(mode,"gold click frames",gold)
    for idx, expected in [(1,(100,149,237)),(-2,(46,139,87))]:
        pos=idx*stride+3*(120*402+200)
        sample=frames[pos:pos+3]
        assert max(abs(a-b) for a,b in zip(sample,expected))<12, list(sample)
    print("decoded 402x252 padded output, both region colors verified",len(frames)//stride,"frames")
