import sys,json,math
from pathlib import Path
# Analysis-only dependencies: numpy and shapely. No Revit execution.
# Install into an analysis environment; the production plugin does not depend on them.
import numpy as np
from shapely.geometry import Polygon,box,Point
from shapely.ops import unary_union
src=Path(sys.argv[1]);out=Path(sys.argv[2]);out.mkdir(exist_ok=True,parents=True)
d=json.loads(src.read_text(encoding='utf-8-sig'))
result=next(s for s in d['Solids'] if s['Role']=='result')
allpts=[p for f in result['Faces'] for t in f['Triangles'] for p in t]
origin=np.min(allpts,axis=0)
faces=[]
for f in result['Faces']:
    if f.get('Normal') is None or f['Normal'][2]>=-1e-8:continue
    rings=[]
    for loop in f['EdgeLoops']:
        pts=[]
        for c in loop:
            pts.extend((np.array(p)-origin)[:2].tolist() for p in c['Points'][:-1])
        if len(pts)>=3:rings.append(pts)
    poly=Polygon()
    for ring in rings: poly=poly.symmetric_difference(Polygon(ring))
    if not poly.is_valid:raise ValueError(('invalid input',f['Index']))
    n=np.array(f['Normal']);p=np.array(f['Origin'])-origin
    a=-n[0]/n[2];b=-n[1]/n[2];c=p[2]-a*p[0]-b*p[1]
    faces.append(dict(id=f['Index'],poly=poly,plane=np.array([a,b,c]),data=f))
coverage=unary_union([f['poly'] for f in faces]);xmin,ymin,xmax,ymax=coverage.bounds
frame=[(xmin-1,ymin-1),(xmax+1,ymin-1),(xmax+1,ymax+1),(xmin-1,ymax+1)]
def halfplane(a,b,c):
    result=[]
    for s,e in zip(frame,frame[1:]+frame[:1]):
        vs=a*s[0]+b*s[1]+c;ve=a*e[0]+b*e[1]+c
        if vs>=0:result.append(s)
        if (vs>=0)!=(ve>=0):
            t=vs/(vs-ve);result.append((s[0]+t*(e[0]-s[0]),s[1]+t*(e[1]-s[1])))
    return Polygon(result) if len(result)>=3 else Polygon()
for i,f in enumerate(faces):
    visible=f['poly']
    for j,g in enumerate(faces):
        if i==j:continue
        diff=f['plane']-g['plane']
        if np.max(np.abs(diff))<1e-8:
            if j<i:visible=visible.difference(g['poly'])
        else:
            clip=halfplane(diff[0],diff[1],diff[2]-1e-8)
            if not clip.is_empty:visible=visible.difference(g['poly'].intersection(clip))
    f['visible']=visible
newcoverage=unary_union([f['visible'] for f in faces])
area_in=sum(f['poly'].area for f in faces);area_out=sum(f['visible'].area for f in faces)
report={'total_faces_before':len(result['Faces']),'downward_faces':len(faces),'vertical_planar_faces':sum(f.get('Normal') is not None and abs(f['Normal'][2])<1e-8 for f in result['Faces']), 'projected_area_before_ft2':area_in,'projected_area_after_ft2':area_out,'removed_overlap_m2':(area_in-area_out)*.3048**2,'coverage_difference_ft2':coverage.symmetric_difference(newcoverage).area,'remaining_double_coverage_ft2':area_out-newcoverage.area,'changed_faces':[]}
for f in faces:
    removed=f['poly'].area-f['visible'].area
    if removed>1e-7:report['changed_faces'].append({'face':f['id'],'removed_m2':removed*.3048**2,'remaining_m2':f['visible'].area*.3048**2})
(out/'analysis.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
meshes=[]
for f in faces:
    geom=f['visible'];polys=[geom] if geom.geom_type=='Polygon' else list(geom.geoms)
    for poly in polys:
        if poly.is_empty:continue
        a,b,c=f['plane']
        meshes.append({'source_face':f['id'],'normal':f['data']['Normal'],'rings':[[[x,y,float(a*x+b*y+c)] for x,y in r.coords] for r in [poly.exterior,*poly.interiors]]})
(out/'lower-envelope.json').write_text(json.dumps({'origin':origin.tolist(),'patches':meshes},indent=2),encoding='utf-8')
# Verify the actual height contract independently of the clipping implementation:
# a visible patch must equal min(z) of ALL original candidate surfaces at that XY.
samples=[]
for f in faces:
    for key in ('poly','visible'):
        geom=f[key]
        parts=[geom] if geom.geom_type=='Polygon' else getattr(geom,'geoms',[])
        samples.extend(p.representative_point() for p in parts if not p.is_empty and p.geom_type=='Polygon')
rng=np.random.default_rng(20261214)
samples.extend(Point(x,y) for x,y in rng.uniform([xmin,ymin],[xmax,ymax],size=(1000,2)))
checked=0
for point in samples:
    candidates=[f for f in faces if f['poly'].covers(point)]
    if not candidates:continue
    visible=[f for f in faces if f['visible'].covers(point)]
    assert visible, 'A covered location lost every lower patch'
    q=np.array([point.x,point.y,1])
    minimum=min(float(f['plane']@q) for f in candidates)
    assert all(abs(float(f['plane']@q)-minimum)<1e-7 for f in visible), 'Upper patch kept over lower surface'
    checked+=1
report['verified_minimum_height_samples']=checked
(out/'analysis.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
assert report['coverage_difference_ft2'] < 1e-6, 'Footprint changed'
assert abs(report['remaining_double_coverage_ft2']) < 1e-6, 'Overlapping lower patches remain'
assert all(p['normal'][2] < -1e-8 for p in meshes), 'Non-bottom face in output'
print(json.dumps(report,indent=2))
