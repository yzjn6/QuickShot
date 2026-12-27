from pathlib import Path
from PIL import Image
import subprocess, sys, tempfile
tool, test = sys.argv[1:]
with tempfile.TemporaryDirectory(prefix="QuickShot_") as root:
    subprocess.run([test, tool, root],check=True,timeout=60)
    with subprocess.Popen([tool,"-v","error","-i",str(Path(root)/"1080.mp4"),"-vf","scale=64:36","-f","rawvideo","-pix_fmt","rgb24","-"],stdout=subprocess.PIPE) as proc:
        frames=len(proc.stdout.read()) // (64*36*3)
        assert proc.wait()==0 and 36<=frames<=95,frames
        print("1080 recording decoded frames", frames)
    for fmt in ["gif","webp"]:
        with Image.open(Path(root)/("裁剪."+fmt)) as im:
            assert im.size == (640,360) and im.n_frames == 18, (fmt,im.size,im.n_frames)
            for i in range(im.n_frames):
                im.seek(i)
                im.load()
            print(fmt,"18 frames decoded")
    video=Path(root)/"裁剪.mp4"
    raw=subprocess.check_output([tool,"-v","error","-i",str(video),"-f","rawvideo","-pix_fmt","rgb24","-"],timeout=15)
    assert len(raw)==640*360*3*36, len(raw)
    print("mp4 36 frames decoded")
