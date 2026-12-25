"""Draws the landscape behind the setup, by night and at sunrise. The dunes are formulas, so nothing here is anyone's photo.

  landscape.py folder [width height]      about two minutes for 980 x 1480
"""
import sys
from concurrent.futures import ProcessPoolExecutor
import cv2
import numpy as np

W, H = (int(sys.argv[2]), int(sys.argv[3])) if len(sys.argv) > 3 else (980, 1480)


def noise(x,z,seed):
    r=np.random.default_rng(seed).random((256,256)).astype(np.float32)
    xi,zi=np.floor(x).astype(int),np.floor(z).astype(int);fx,fz=x-xi,z-zi
    fx,fz=fx*fx*fx*(fx*(fx*6-15)+10),fz*fz*fz*(fz*(fz*6-15)+10)
    a=r[zi&255,xi&255];b=r[zi&255,(xi+1)&255];c=r[(zi+1)&255,xi&255];d=r[(zi+1)&255,(xi+1)&255]
    return (a+(b-a)*fx)+((c+(d-c)*fx)-(a+(b-a)*fx))*fz
def ridge(p,s=.72):   # long windward slope, short steep lee side, rounded foot
    f=p-np.floor(p);u=np.where(f<s,f/s,(1-f)/(1-s));return np.where(f<s,u*u*(3-2*u)*.45+u*.55,u**1.15)
def height(x,z,fine=False):
    wx=x+2.2*noise(x*.22,z*.22,1)+.7*noise(x*.6,z*.6,2);wz=z+2.6*noise(x*.2+9,z*.16,3)
    amp=.25+1.0*noise(x*.13+4,z*.12+2,4)
    h=1.25*amp*ridge(.17*wx+.21*wz)+.30*(.3+noise(x*.3,z*.3,8))*ridge(.33*wx-.24*wz+.4)*np.clip(1.25-.05*z,.25,1)
    h=h+.10*noise(x*.9,z*.9,5)
    if fine:h=h+.0022*np.sin(46*(x*.75+z*.35)+5*noise(x*2,z*2,6)+9*noise(x*.7,z*.7,9))*np.clip(1.6-.16*z,0,1)
    return h.astype(np.float32)


def strip(rows):
    """Finds where the look of every pixel in these rows meets the sand, and how the light falls there."""
    A,B=rows
    v,u=np.mgrid[A:B,0:W].astype(np.float32);u=(u+.5-W/2)/W;v=(v+.5-H*.42)/W
    cam=np.array([0,1.95,-1.0],np.float32)
    dx,dy,dz=u*1.05,-v*1.05-.045,np.ones_like(u);n=np.sqrt(dx*dx+dy*dy+dz*dz);dx,dy,dz=dx/n,dy/n,dz/n
    t=np.full((B-A,W),.4,np.float32);prev=t.copy();hit=np.zeros((B-A,W),bool);step=.012
    T=.4
    while T<46:
        go=~hit&(dy*T+cam[1]<3.2)
        if go.any():
            y=cam[1]+dy[go]*T;h=height(dx[go]*T,cam[2]+dz[go]*T);b=y<h
            i=np.flatnonzero(go.ravel())[b];t.ravel()[i]=T;prev.ravel()[i]=T-step;hit.ravel()[i]=True
        step=max(.012,T*.0052);T+=step
    lo,hi=prev[hit],t[hit];X,Y,Z=dx[hit],dy[hit],dz[hit]
    for _ in range(9):
        m=(lo+hi)/2;b=cam[1]+Y*m<height(X*m,cam[2]+Z*m);hi=np.where(b,m,hi);lo=np.where(b,lo,m)
    D=hi;px,pz=X*D,cam[2]+Z*D;e=np.maximum(.004,D*.0016)
    h0=height(px,pz,True);nx=(h0-height(px+e,pz,True))/e;nz=(h0-height(px,pz+e,True))/e;l=np.sqrt(nx*nx+nz*nz+1);N=np.stack([nx,np.ones_like(nx),nz])/l
    def shadow(L):
        s=np.ones_like(D);k=.05
        while k<7:
            s=np.minimum(s,np.clip(.5+9*(h0+.012+L[1]*k-height(px+L[0]*k,pz+L[2]*k))/k,0,1));k*=1.17
        return s
    return dict(hit=hit,D=D,N=N,dy=dy,u=u,v=v,h=h0,sL=shadow(np.array([-.86,.26,.44])),sM=shadow(np.array([.70,.34,.63])))


def main(folder):
    with ProcessPoolExecutor() as pool:
        gs=list(pool.map(strip,[(H*k//8,H*(k+1)//8) for k in range(8)]))
    hit,dy,u,v=[np.concatenate([g[k] for g in gs]) for k in('hit','dy','u','v')];D,h0,sL,sM=[np.concatenate([g[k] for g in gs]) for k in('D','h','sL','sM')];N=np.concatenate([g['N'].T for g in gs]);h,w=hit.shape
    def lin(*c):return (np.array(c,np.float32)/255)**2.2
    def view(L,s,sun,amb,sand,skyT,skyB,haze,far,glowx,glow,exp,rim=0):
        L=np.array(L)/np.linalg.norm(L);d=np.clip(N@L,0,1)*s
        grey=.5+.5*N[:,1]
        c=sand*(sun*d[:,None]*1.0+amb*grey[:,None]*(.55+.45*s[:,None])+.10*amb*np.clip(h0,0,1.5)[:,None])
        f=1-np.exp(-np.maximum(D-3,0)*haze);el=np.clip(dy/.42,0,1)**.62
        sky=skyB+(skyT-skyB)*el[...,None];r=np.sqrt((u-glowx)**2+(v*1.5)**2);sky=sky+glow*np.exp(-(r/.34)**1.3)[...,None]
        hz=skyB+glow*np.exp(-(np.abs(u-glowx)/.4)**1.5)[...,None]*.7
        c=c+sand*lin(120,138,176)*rim*(np.clip(N@np.array([-.86,.26,.44]),0,1)*sL)[:,None]
        im=sky.copy();im[hit]=c*(1-f[:,None])+far*hz[hit]*f[:,None]
        im=im*exp;im=im*(1+im*.12)/(1+im);return im**(1/2.2)
    sand=lin(228,206,186)
    P={'night':dict(L=(.70,.34,.63),s=sM,sun=lin(176,192,222)*1.5,amb=lin(74,88,116)*.5,sand=sand,skyT=lin(11,13,20),skyB=lin(52,60,80),haze=.055,far=.9,glowx=.6,glow=lin(70,84,110)*.35,exp=1.25,rim=.42),
    'dawn':dict(L=(-.86,.26,.44),s=sL,sun=lin(255,186,130)*3.0,amb=lin(118,122,160)*.75,sand=sand,skyT=lin(74,98,146),skyB=lin(240,196,168),haze=.05,far=.95,glowx=-.5,glow=lin(255,190,130)*.8,exp=1.7)}
    for k,p in P.items():
        im=view(**p)
        im=(np.clip(im,0,1)*255).astype(np.uint8);dm=np.zeros((H,W),np.float32)+60;dm[hit]=D;ld=np.log(dm)
        e=(cv2.dilate(ld,np.ones((3,3)))-cv2.erode(ld,np.ones((3,3)))>.05).astype(np.uint8);e=cv2.GaussianBlur(cv2.dilate(e,np.ones((5,5))).astype(np.float32),(0,0),1)[...,None]
        sm=cv2.GaussianBlur(cv2.medianBlur(im,7),(0,0),.9);im=(im*(1-e)+sm*e)/255.
        if k=='night':
            r=np.random.default_rng(3);im2=np.zeros((H,W),np.float32)
            for _ in range(int(150)):
                x,y=r.integers(2,W-2),int(r.random()**1.5*H*.44)
                if not hit[y,x]:im2[y,x]=r.random()**3*.6*(1-y/(H*.46))+.1*(1-y/(H*.46))
            im=im+(im2+cv2.GaussianBlur(im2,(0,0),W/900)*1.3)[...,None]
        im=im+np.random.default_rng(1).normal(0,.006,im.shape[:2])[...,None]
        im=(np.clip(im,0,1)*255).astype(np.uint8);cv2.imwrite(f'{folder}/{k}.jpg',im[...,::-1],[1,88])


if __name__ == "__main__":
    main(sys.argv[1])
