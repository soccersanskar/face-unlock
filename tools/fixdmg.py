"""Takes Finder's marks off the app inside a disk image, so its signature is whole again. python -I fixdmg.py in.dmg out.dmg"""
import sys,struct,plistlib,zlib,lzma,re
src,dst=sys.argv[1:3]
d=open(src,'rb').read(); k=bytearray(d[-512:]); assert k[:4]==b'koly'
do,dl=struct.unpack('>QQ',k[24:40]); xo,xl=struct.unpack('>QQ',k[216:232]); p=plistlib.loads(d[xo:xo+xl])
fork=d[do:do+dl]; assert zlib.crc32(fork)==struct.unpack('>I',k[88:92])[0],'data checksum'
blk=p['resource-fork']['blkx']; out=bytearray(); sums=b''; changed=0; end=0
pat=re.compile(re.escape(struct.pack('>IH',2,13)+'FaceNotch.app'.encode('utf-16-be'))+b'\x00\x01',re.S)
for b in blk:
    m=bytearray(b['Data']); n=struct.unpack('>I',m[200:204])[0]; base=struct.unpack('>Q',m[24:32])[0]; size=struct.unpack('>Q',m[16:24])[0]*512
    raw=bytearray(size); ch=[]
    for i in range(n):
        t,_,s,c,o,l=struct.unpack('>IIQQQQ',m[204+40*i:244+40*i]); ch.append((t,s*512,c*512,base+o,l))
        if t==0x80000008:
            x=lzma.decompress(fork[base+o:base+o+l]); assert len(x)==c*512; raw[s*512:(s+c)*512]=x
        elif t==1: raw[s*512:(s+c)*512]=fork[base+o:base+o+l]
        else: assert t in (2,0,0xffffffff),hex(t)
    old=struct.unpack('>I',m[72:76])[0]
    def total(): # parts nobody uses aren't counted
        v=0
        for t,s,c,o,l in ch:
            if t not in (2,0xffffffff): v=zlib.crc32(raw[s:s+c],v)
        return v
    crc=total()
    if ' (Apple_Free' in b['Name']: assert old==0
    else: assert old==crc,(b['Name'],hex(old),hex(crc))
    if 'Apple_HFS' in b['Name']:
        assert raw[1024:1026] in (b'H+',b'HX'); before=bytes(raw)
        hits=[x.start() for x in pat.finditer(raw)]; print('records',len(hits))
        for h in hits:
            r=h+6+26; fi=raw[r+48:r+80]; print(' finder marks',fi.hex()); assert fi[8:10]==b'\x00\x10' and not any(fi[:8]+fi[10:16]); raw[r+48+9]=0; changed+=1 # "hide the extension", the only mark
        # Only this one byte may differ.
        print(' bytes changed',sum(a!=c for a,c in zip(before,raw)) if before!=bytes(raw) else 0)
        open(dst+'.hfs','wb').write(raw)
        crc=total(); m[72:76]=struct.pack('>I',crc)
    sums+=m[72:76]
    for i,(t,s,c,o,l) in enumerate(ch):
        if t in(0x80000008,1):
            x=fork[o:o+l]
            if t!=1 and lzma.decompress(x)!=bytes(raw[s:s+c]):
                # Kept as it is: macOS reads that in every kind of image.
                x=bytes(raw[s:s+c]); m[204+40*i:208+40*i]=struct.pack('>I',1)
            m[204+40*i+24:204+40*i+40]=struct.pack('>QQ',len(out)-base,len(x)); out+=x
        else:
            m[204+40*i+24:204+40*i+32]=struct.pack('>Q',len(out)-base)
    b['Data']=bytes(m)
master=struct.unpack('>I',k[360:364])[0]
oldsums=b''.join(b['Data'][72:76] for b in plistlib.loads(d[xo:xo+xl])['resource-fork']['blkx'])
assert zlib.crc32(oldsums)==master,'master checksum'
x=plistlib.dumps(p,sort_keys=False)
k[32:40]=struct.pack('>Q',len(out)); k[24:32]=bytes(8); k[216:232]=struct.pack('>QQ',len(out),len(x))
k[88:92]=struct.pack('>I',zlib.crc32(out)); k[360:364]=struct.pack('>I',zlib.crc32(sums))
open(dst,'wb').write(out+x+k); print('changed',changed,len(d),'->',len(out+x+k))
