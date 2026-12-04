import sys; sys.path.insert(0,'.')
import numpy as np, shaft as s
from scipy import ndimage
B=s.B; K=s.KINDS
op=np.array([k is not None and k[1]=='cube' for k in K])[B]
P=np.pad(op,1)
def faces(o):
    tot=0; runs=0
    for ax in range(3):
        for sg in (1,-1):
            nb=np.roll(P,-sg,ax)[1:-1,1:-1,1:-1]
            vis=o&~nb
            tot+=vis.sum()
            # 1 方向にまとめた数（同じ種類が続く所を 1 枚に）
            m_ax=[a for a in range(3) if a!=ax][0]
            idv=np.where(vis,B,0).astype(np.int16)
            prev=np.roll(idv,1,m_ax); runs+=((idv>0)&(idv!=prev)).sum()
    return tot,runs
t,r=faces(op); print('opaque faces',t,'1D-merged',r)
# 縮小（遠景）：4x4x4 で多数決
for f in (2,4):
    X,Y,Z=[n//f*f for n in op.shape]
    d=op[:X,:Y,:Z].reshape(X//f,f,Y//f,f,Z//f,f).mean(axis=(1,3,5))>0.5
    Pd=np.pad(d,1); tt=0
    for ax in range(3):
        for sg in (1,-1): tt+=(d&~np.roll(Pd,-sg,ax)[1:-1,1:-1,1:-1]).sum()
    print('LOD',f,'faces',tt)
cut=np.isin(B,[i for i,k in enumerate(K) if k and k[1] in('leaf','cross')]).sum()
print('leaf/cross blocks',cut)
