"""Stage verified x64 dependencies from upstream. Only used by the build."""
import argparse
import hashlib
from pathlib import Path
from urllib.request import Request, urlopen
from zipfile import ZipFile
import shutil

ROOT = Path(__file__).resolve().parent
DEST = ROOT / "offline"
DATA = "https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/87416418657359cb625c412a48b6e1d6d41c29bd/"
PYPI = "https://files.pythonhosted.org/packages/"
MODELS = "https://argos-net.com/v1/"
FILES = [
    ("https://www.python.org/ftp/python/3.11.9/python-3.11.9-embed-amd64.zip", "009d6bf7e3b2ddca3d784fa09f90fe54336d5b60f0e0f305c37f400bf83cfd3b"),
    (PYPI+"08/55/4aeb91b5f72883327d59f3f5bcbf03f65328abecfda5261320cc21a648f4/ctranslate2-4.6.3-cp311-cp311-win_amd64.whl","fa2f3dcda893a3f4dedeb32b5059e4085738934d93ea8dccdce4bbef2be5d3dc"),
    (PYPI+"32/b8/f709977f5fda195ae1ea24f24e7c581163b6f142b1005bc3d0bbfe4d7082/sentencepiece-0.2.1-cp311-cp311-win_amd64.whl","82d9ead6591015f009cb1be1cb1c015d5e6f04046dbb8c9588b931e869a29728"),
    (PYPI+"ce/92/5a10262c2a489d5854f96d69e287923d6f720c4935dd26634deb7a5426e9/msvc_runtime-14.44.35112-cp311-cp311-win_amd64.whl","aba7fbe71897d25ed53fbb7f391e9f50289378a8a9ae218ba18530c663448391"),
    ("https://api.nuget.org/v3-flatcontainer/tesseract/5.2.0/tesseract.5.2.0.nupkg","202d82fc7c7d8384df7da57206d5e1f456ccdabd648c46e67cdfaa3a911d4795"),
    (DATA+"eng.traineddata","7d4322bd2a7749724879683fc3912cb542f19906c83bcc1a52132556427170b2"),
    (DATA+"chi_sim.traineddata","a5fcb6f0db1e1d6d8522f39db4e848f05984669172e584e8d76b6b3141e1f730"),
    (DATA+"LICENSE","cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30"),
    (MODELS+"translate-en_zh-1_9.argosmodel","433e7c4f034d87fbe2353161e05f18646d7999452f801a4e1f0378522b9850ab"),
    (MODELS+"translate-zh_en-1_9.argosmodel","62e7af5a3a48b530e47b7b3e5c78c2de79073ecd815750d2bf3ab35b4a67da2d"),
]

def valid(path, sha):
    if not path.is_file():
        return False
    h = hashlib.sha256()
    with path.open("rb") as f:
        for buf in iter(lambda:f.read(1024*1024), b""):
            h.update(buf)
    return h.hexdigest() == sha

def stage(path):
    name = path.name
    if name.endswith("traineddata"):
        shutil.copyfile(path, DEST / "tessdata" / name)
        return
    if name.endswith("LICENSE.txt"):
        shutil.copyfile(path, DEST / "licenses" / "Apache-2.0.txt")
        return
    with ZipFile(path) as z:
        def save(part, file):
            out = DEST / file
            out.parent.mkdir(parents=True, exist_ok=True)
            with z.open(part) as source, out.open('wb') as output:
                shutil.copyfileobj(source, output)
        if name.startswith("python-"):
            for part in ("python.exe","python3.dll","python311.dll","python311.zip","python311._pth",
                         "libffi-8.dll","_ctypes.pyd","unicodedata.pyd","vcruntime140.dll","vcruntime140_1.dll"):
                save(part,part)
            save("LICENSE.txt","licenses/CPython.txt")
        elif name.startswith("msvc_"):
            save("msvc_runtime-14.44.35112.data/data/msvcp140.dll","msvcp140.dll")
            save("msvc_runtime-14.44.35112.dist-info/licenses/LICENSE","licenses/MSVC.txt")
        elif name.startswith("tesseract."):
            for part in ("tesseract50.dll","leptonica-1.82.0.dll"):
                save("x64/"+part,part)
        elif name.startswith("sentencepiece-"):
            for part in ("__init__.py","_version.py","_sentencepiece.cp311-win_amd64.pyd"):
                save("sentencepiece/"+part,"sentencepiece/"+part)
        elif name.startswith("ctranslate2-"):
            for part in ("_ext.cp311-win_amd64.pyd","ctranslate2.dll","libiomp5md.dll"):
                save("ctranslate2/"+part,part)
        elif name.endswith(".argosmodel"):
            pair = name.split("-")[1]
            for part in ("model/config.json","model/model.bin","model/shared_vocabulary.json","sentencepiece.model","README.md","metadata.json"):
                save(path.stem+"/"+part,"models/"+pair+"/"+part)

def main():
    cli = argparse.ArgumentParser()
    cli.add_argument("--cache",type=Path,default=ROOT/".offline-cache")
    cache = cli.parse_args().cache
    for sub in (cache,DEST/"tessdata",DEST/"licenses"):
        sub.mkdir(parents=True,exist_ok=True)
    for url,sha in FILES:
        name = "tessdata-LICENSE.txt" if url.endswith("/LICENSE") else url.split("/")[-1]
        file = cache/name
        if not valid(file,sha):
            partial = cache/(name+".partial")
            with urlopen(Request(url,headers={"User-Agent":"QingTime-Build/1.4"}),timeout=180) as resp, partial.open("wb") as out:
                shutil.copyfileobj(resp,out)
            if not valid(partial,sha):
                raise ValueError("Checksum failed: "+name)
            partial.replace(file)
        stage(file)
        print("OK", name)
    shutil.copyfile(ROOT/"OfflineNotices.txt",DEST/"licenses"/"Notices.txt")
if __name__=="__main__":
    main()
