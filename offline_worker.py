"""Local-only worker. One job per process, no image or recognized text is saved."""
import sys, json, os
from pathlib import Path

def translate(pair, lines):
    import sentencepiece
    import _ext
    root=Path("models")/pair
    codec=sentencepiece.SentencePieceProcessor(model_proto=(root/"sentencepiece.model").read_bytes())
    translator=_ext.Translator(str(root/"model"),device="cpu",compute_type="int8",intra_threads=min(4,os.cpu_count() or 2))
    encoded=[]
    owners=[]
    for i,line in enumerate(lines):
        tokens=codec.encode(line,out_type=str)
        for start in range(0,len(tokens),150):
            owners.append(i)
            encoded.append(tokens[start:start+150])
    results=[""]*len(lines)
    for offset in range(0,len(encoded),16):
        batch=encoded[offset:offset+16]
        translated=translator.translate_batch(batch,beam_size=2,max_decoding_length=min(330,40+3*max(map(len,batch))),
            no_repeat_ngram_size=4,disable_unk=True)
        for j,item in enumerate(translated):
            i=owners[offset+j]
            value="".join(item.hypotheses[0]).replace("▁"," ").strip()
            results[i]=(" " if pair=="zh_en" else "").join(filter(None,[results[i],value]))
    return [result or line for result,line in zip(results,lines)]

def ocr(image):
    import ctypes as c
    P,I,S=c.c_void_p,c.c_int,c.c_char_p
    def bind(lib,name,ret,*args):
        f=getattr(lib,name)
        f.restype=ret
        f.argtypes=args
        return f
    lepton=c.CDLL(str(Path("leptonica-1.82.0.dll").resolve()))
    engine=c.CDLL(str(Path("tesseract50.dll").resolve()))
    def tess(name,ret,*args):
        return bind(engine,"Tess"+name,ret,*args)
    pix=P(bind(lepton,"pixReadMemPng",P,S,c.c_size_t)(image,len(image)))
    if not pix: raise ValueError("PNG")
    api=tess("BaseAPICreate",P)()
    it=None
    try:
        if not api or tess("BaseAPIInit3",I,P,S,S)(api,b"./tessdata",b"chi_sim+eng")!=0:
            raise RuntimeError("Init")
        tess("BaseAPISetPageSegMode",None,P,I)(api,11)
        tess("BaseAPISetImage2",None,P,P)(api,pix)
        tess("BaseAPISetSourceResolution",None,P,I)(api,160)
        if tess("BaseAPIRecognize",I,P,P)(api,None):raise RuntimeError("Recognition")
        it=tess("BaseAPIGetIterator",P,P)(api)
        output=[]
        if it:
            get_page=tess("ResultIteratorGetPageIterator",P,P)
            get_box=tess("PageIteratorBoundingBox",I,P,I,*([c.POINTER(I)]*4))
            get_text=tess("ResultIteratorGetUTF8Text",P,P,I)
            release=tess("DeleteText",None,P)
            advance=tess("ResultIteratorNext",I,P,I)
            # Iterate symbols, retaining Tesseract's line text for spaces/translation.
            starts=tess("PageIteratorIsAtBeginningOf",I,P,I)
            def read_item(level):
                coords=[I() for _ in range(4)]
                text=get_text(it,level)
                if not text:return
                try:
                    value=c.string_at(text).decode("utf-8","replace").strip()
                    if value and get_box(get_page(it),level,*(c.byref(i) for i in coords)):
                        return [value]+[i.value for i in coords]
                finally:release(text)
            line=None
            while True:
                if line is None or starts(get_page(it),2):
                    line=read_item(2)
                    if line:
                        line.append([])
                        output.append(line)
                symbol=read_item(4)
                if symbol and line:
                    line[5].append(symbol)
                if not advance(it,4):break
        return output
    finally:
        if it:tess("ResultIteratorDelete",None,P)(it)
        if api:tess("BaseAPIDelete",None,P)(api)
        bind(lepton,"pixDestroy",None,c.POINTER(P))(c.byref(pix))

if __name__=="__main__":
    try:
        task=sys.argv[1]
        assert task in ("read","en_zh","zh_en")
        raw=sys.stdin.buffer.read()
        output=ocr(raw) if task=="read" else translate(task,json.loads(raw))
        sys.stdout.buffer.write(json.dumps(output,ensure_ascii=True).encode("ascii"))
    except Exception as error:
        sys.stderr.write(type(error).__name__)
        sys.exit(2)
