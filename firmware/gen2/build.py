# SPDX-License-Identifier: MIT
# Copyright (c) 2026 mrphyslaw
"""Rebuild the separate Gen 2 ECU RAM program with Zig 0.15.2."""
from pathlib import Path
import argparse, hashlib, json, os, re, shutil, struct, subprocess
HERE=Path(__file__).resolve().parent
def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--zig',default=shutil.which('zig'))
    parser.add_argument('--output',type=Path,required=True,help='New build directory outside the source tree')
    args=parser.parse_args()
    if not args.zig: parser.error('Pass --zig with a Zig 0.15.2 executable')
    assert subprocess.check_output([args.zig,'version'],text=True).strip()=='0.15.2','Use Zig 0.15.2'
    out=args.output.resolve();out.mkdir(parents=True,exist_ok=True)
    assert out!=HERE and not out.is_relative_to(HERE),'Use a separate build directory'
    os.environ['ZIG_GLOBAL_CACHE_DIR']=str(out/'compiler-cache')
    os.environ['ZIG_LOCAL_CACHE_DIR']=str(out/'compiler-cache/local')
    (out/'tmp').mkdir(exist_ok=True)
    for key in ('TMPDIR','TMP','TEMP'):os.environ[key]=str(out/'tmp')
    audit=json.loads((HERE/'vendor/manifest.json').read_text(encoding='utf-8'))
    assembly=['.section .text.vendor,"ax",@progbits']
    for row in audit['routines']:
        source=(HERE/'vendor'/ (row['name']+'.c')).read_bytes()
        assert hashlib.sha256(source).hexdigest()==row['sourceSha256']
        body=source.decode('ascii').split('{',1)[1].split('}',1)[0]
        raw=b''.join(struct.pack('>I',int(word,16)) for word in re.findall(r'0x[0-9A-Fa-f]{8}',body))
        assert hashlib.sha256(raw).hexdigest()==row['codeSha256']
        file=out/(row['name']+'.bin');file.write_bytes(raw)
        assembly+=['.balign 4','.global '+row['name'],row['name']+':','.incbin "'+file.as_posix()+'"']
    (out/'vendor.S').write_text('\n'.join(assembly)+'\n',encoding='ascii')
    flags=['-target','powerpc-freestanding-eabi','-mcpu=generic','-mno-altivec','-Oz','-g',
        '-ffreestanding','-fno-builtin','-fno-stack-protector','-fno-pic','-fno-asynchronous-unwind-tables','-fno-unwind-tables']
    for name,source in [('entry',HERE/'entry.S'),('driver',HERE/'driver.c'),('vendor',out/'vendor.S')]:
        subprocess.run([args.zig,'cc',*flags,'-c',str(source),'-o',str(out/(name+'.o'))],check=True)
    subprocess.run([args.zig,'cc',*flags,'-nostdlib','-Wl,-T,'+str(HERE/'layout.ld'),'-Wl,--build-id=none','-Wl,--entry=initialize_entry',
        str(out/'entry.o'),str(out/'driver.o'),str(out/'vendor.o'),'-o',str(out/'driver.elf')],check=True)
    elf=(out/'driver.elf').read_bytes()
    assert elf[:6]==b'\x7fELF\x01\x02'
    phoff,=struct.unpack_from('>I',elf,28);phsize,phcount=struct.unpack_from('>HH',elf,42)
    segments=[]
    for i in range(phcount):
        kind,offset,at,physical,length,memory,mode,align=struct.unpack_from('>IIIIIIII',elf,phoff+i*phsize)
        if kind==1 and at<0x40009000 and at+length>0x40008000 and length:
            assert length==memory,'No uninitialized BSS allowed'
            start,end=max(at,0x40008000),min(at+length,0x40009000)
            segments.append((start,elf[offset+start-at:offset+end-at]))
    size=max(at+len(data)for at,data in segments)-0x40008000
    image=bytearray(b'\xff'*((size+7)&~7))
    for at,data in segments:image[at-0x40008000:at-0x40008000+len(data)]=data
    assert len(image)<=4096 and image[:4]==b'\x01\x00\xff\x55'
    digest=hashlib.sha256(image).hexdigest()
    assert digest=='fc5c00b15bc5594ea6e8af7d934697b381fa7caf934526e97bb72916255b2468','Driver differs from bench-tested image'
    (out/'driver.bin').write_bytes(image)
    print(json.dumps(dict(bytes=len(image),sha256=digest,matchesCommitted=image==(HERE/'driver.bin').read_bytes())))
if __name__=='__main__':main()
