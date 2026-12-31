"""Generate an allowlisted catalog and source packages. No installed user data."""
from pathlib import Path
import argparse, hashlib, json, subprocess, zipfile
ROOT=Path(__file__).resolve().parents[1]
IDS=("Tracker","Audio","Launcher","Library","Vault","Hub")
def sha(data): return hashlib.sha256(data).hexdigest().upper()
def allowed(p):
    return p.suffix.lower() in (".cmd",".ps1",".cs",".md",".txt",".json",".jsonl",".ico",".png",".wav",".html",".css",".js") and p.name not in ("aeon-install.json","audio-test.txt","self-test.txt","monitor-test.txt","launcher-test.txt","library-test.txt","vault-test.txt","aeon-audio-install.txt")
def build():
    modules=[]
    for mid in IDS:
        base=ROOT/("AEON-"+mid)
        version=(base/"Version.txt").read_text().strip()
        records=[]
        for p in sorted(base.rglob("*"),key=lambda p:p.relative_to(base).as_posix()):
            if p.is_file() and allowed(p):
                assert not p.is_symlink(),p
                data=p.read_bytes()
                assert 0<len(data)<=32*1024*1024,p
                records.append(dict(Path=p.relative_to(base).as_posix(),Sha256=sha(data),Bytes=len(data)))
        assert any(x["Path"]=="Atualizar.ps1" for x in records)
        modules.append(dict(Id=mid,Version=version,Files=records))
    return dict(Schema=1,Modules=modules)
def output(data,p): p.write_text(json.dumps(data,indent=2,ensure_ascii=True)+"\n",encoding="utf-8")
def main():
    ap=argparse.ArgumentParser();ap.add_argument("--release",help="Immutable aeon-<commit SHA> tag");ap.add_argument("--out",default="dist");ap.add_argument("--verify",action="store_true")
    a=ap.parse_args();c=build()
    if a.verify:
        old=json.loads((ROOT/"catalog.json").read_text(encoding="utf-8"))
        if old!=c:
            expected={m["Id"]+"/"+f["Path"]:(f["Sha256"],f["Bytes"]) for m in old["Modules"] for f in m["Files"]}
            actual={m["Id"]+"/"+f["Path"]:(f["Sha256"],f["Bytes"]) for m in c["Modules"] for f in m["Files"]}
            print("Catalog differences:", sorted(k for k in expected.keys()|actual.keys() if expected.get(k)!=actual.get(k)))
            raise SystemExit("Catalog outdated; run python tools/package.py")
    elif not a.release: output(c,ROOT/"catalog.json")
    if a.release:
        out=ROOT/a.out;out.mkdir(parents=True,exist_ok=True);c["Tag"]=a.release
        for m in c["Modules"]:
            name=f"AEON-{m['Id']}-v{m['Version']}.zip";f=out/name
            with zipfile.ZipFile(f,"w",zipfile.ZIP_DEFLATED,compresslevel=9) as z:
                for r in m["Files"]:
                    p=ROOT/f"AEON-{m['Id']}"/r["Path"]
                    z.write(p,p.relative_to(ROOT).as_posix())
            with zipfile.ZipFile(f) as z: assert z.testzip() is None
            data=f.read_bytes();m.update(Package=name,PackageSha256=sha(data),PackageBytes=len(data))
        output(c,out/"aeon-catalog.json")
if __name__=="__main__":main()
