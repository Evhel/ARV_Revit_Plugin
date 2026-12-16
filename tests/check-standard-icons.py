"""Verify only the requested symbol/font edits and preservation of original artwork."""
from pathlib import Path
import hashlib,json,re,xml.etree.ElementTree as E
from PIL import Image
root=Path(__file__).resolve().parents[1];images=root/'src/ARV_Ribbon/Images';originals=root/'assets/icon-originals-1.17.0';assets=root/'assets/icon-standard-20261026'
stars=set('CeilingFinish CopyView CurtainViews DoorsViews ElementViews FloorFinish LayerFlag MasonryDimensions NewSheet Plinth RoomElevations WallFinish Worksets'.split())
fonts=set('Category SubCategory HideKat HideSubK ShowCategory ShowSubCategory Worksets ViewNumber'.split())
badges={'AnalyticalOn':'CheckSmall','AnalyticalOff':'CrossSmall','RebarRelease':'LockOpenYellow12','RebarReset':'LockClosedBlue12','LayerFlagSettings':'GearSmall','SignaturesShow':'LampSmallOn','SignaturesHide':'LampSmallOff'}
redrawn={'ParameterBrush'}
new_icons={'FloorSchedule','FinishCheck'}
maintenance_icons={'ResetFinishCheck','UpdateRoomNumbers','UpdateFinishContours','CheckFinishWalls','FinishChanges'}
changed=stars|fonts|set(badges)|redrawn;restored=[]
owner=root/'assets/owner-icons-20261027'
for line in (assets/'SHA256SUMS.txt').read_text(encoding='utf-8-sig').splitlines():
 expected,name=line.split(maxsplit=1);assert hashlib.sha256((assets/name.strip().lstrip('*')).read_bytes()).hexdigest()==expected.lower()
def tree(n):return (n.tag,dict(n.attrib),[tree(z) for z in n])
for file in sorted(images.glob('*.png')):
 name=file.stem
 if name in maintenance_icons:
  im=Image.open(file).convert('RGBA');assert im.size==(32,32) and im.getpixel((0,0))[3]==0
  svg=E.parse(images/(name+'.svg')).getroot();assert all(n.tag.split('}')[-1] not in ('text','image') for n in svg.iter())
  if name=='ResetFinishCheck':
   group=next(n for n in svg if n.attrib.get('data-approved-symbol')=='CrossSmall')
   expected=[n for n in E.parse(assets/'CrossSmall.svg').getroot() if n.tag.split('}')[-1]!='title'];assert [tree(n) for n in group]==[tree(n) for n in expected]
  if name=='UpdateRoomNumbers':assert any(n.attrib.get('data-text')=='№' and n.attrib.get('data-approved-font')=='Segoe UI Semibold' for n in svg)
  if name in ('UpdateRoomNumbers','UpdateFinishContours','FinishChanges'):assert any(n.attrib.get('data-action')=='refresh' for n in svg)
  if name=='UpdateFinishContours':assert list(svg)[0].attrib['d']==list(E.parse(images/'FloorSchedule.svg').getroot())[1].attrib['d']
  if name=='CheckFinishWalls':assert any(n.attrib.get('data-action')=='search' for n in svg) and 'CreationStar' not in E.tostring(svg,encoding='unicode') and '#FFD800' not in E.tostring(svg,encoding='unicode')
  continue
 if name in new_icons:
  im=Image.open(file).convert('RGBA');assert im.size==(32,32) and im.getpixel((0,0))[3]==0
  svg=E.parse(file.with_suffix('.svg')).getroot();paths=svg.findall('{http://www.w3.org/2000/svg}path')
  assert len(paths)==(1 if name=='FloorSchedule' else 6)
  assert all(p.attrib.get('stroke-width')=='1' and p.attrib.get('stroke')=='#57007F' for p in paths)
  raw=file.with_suffix('.svg').read_text(encoding='utf-8-sig');assert not re.search(r'<(?:text|image)\b|href=|font-family=|CreationStar',raw)
  if name=='FloorSchedule':assert all(not(r>180 and g>140 and b<90) for r,g,b,a in (im.getpixel((x,y)) for y in range(32) for x in range(32)) if a)
  else:assert any(p.attrib.get('fill')=='#FFD800' for p in paths) and any(p.attrib.get('fill')=='#AF70CD' for p in paths)
  continue
 if name in ('Analytical','MasonryDimensions'):
  assert file.read_bytes()==(owner/file.name).read_bytes(),(name,'owner PNG changed')
  continue
 if name not in changed:
  assert file.read_bytes()==(originals/file.name).read_bytes(),name
  restored.append(name);continue
 im=Image.open(file).convert('RGBA');assert im.size==(32,32)
 svg=E.parse(file.with_suffix('.svg')).getroot();raw=file.with_suffix('.svg').read_text(encoding='utf-8')
 assert not re.search(r'<(?:text|image)\b|href=|font-family=',raw)
 if name not in fonts and name not in redrawn:
  old=[n for n in E.parse(originals/(name+'.svg')).getroot() if not n.attrib.get('id','').startswith('ref-CreationStar-')]
  if name in ('RebarRelease','RebarReset'):old=old[:3]
  if name in ('AnalyticalOn','AnalyticalOff'):old=list(E.parse(owner/'Analytical.svg').getroot())
  if name=='LayerFlagSettings':old=old[:2]
  if name in ('SignaturesShow','SignaturesHide'):old=old[:1]
  layer=next(n for n in svg if n.attrib.get('data-original-layer'))
  assert [tree(n) for n in layer]==[tree(n) for n in old],(name,'original artwork changed')
 for group in svg:
  symbol=group.attrib.get('data-approved-symbol')
  if not symbol or symbol=='CreationStar':continue
  master=[n for n in E.parse(assets/(symbol+'.svg')).getroot() if not n.tag.endswith('title')]
  assert [tree(n) for n in group]==[tree(n) for n in master],(name,'template changed')
  ref=Image.open(assets/(symbol+'.png')).convert('RGBA')
  for y in range(32):
   for x in range(32):
    c=ref.getpixel((x,y))
    if c[3]==255:assert im.getpixel((x,y))==c,(name,symbol,x,y)
 if name in ('AnalyticalOn','AnalyticalOff'):
  base=Image.open(owner/'Analytical.png').convert('RGBA');badge=Image.open(assets/(badges[name]+'.png')).convert('RGBA')
  for y in range(32):
   for x in range(32):
    if badge.getpixel((x,y))[3]==0:assert im.getpixel((x,y))==base.getpixel((x,y)),(name,'base pixels changed',x,y)
 if name in stars:
  ref=Image.open(assets/'CreationStar.png').convert('RGBA')
  for y in range(7):
   for x in range(7):
    c=ref.getpixel((x,y))
    if c[3]:assert im.getpixel((x+2,y+2))==c,(name,'star',x,y)
 if name in fonts:assert 'data-approved-font="Segoe UI Semibold"' in raw,name
 if name=='Worksets':
  assert im.getchannel('A').crop((4,8,25,23)).getextrema()==(255,255),'Transparent pixels under РН'
 if name in redrawn:
  assert all(n.attrib.get('stroke-width','1')=='1' for n in svg if n.attrib.get('stroke') not in (None,'none'))
source=(root/'src/ARV_Ribbon/Class1.cs').read_text(encoding='utf-8-sig');used=set(re.findall(r'"([A-Za-z]+\.png)"',source));assert len(used)==53
for name in used:assert (images/name).is_file()
ui=(root/'src/Productivity/SessionServices.cs').read_text(encoding='utf-8-sig');assert 'Content="⚙"' not in ui and 'Common/GearUi20.png' in ui
out=root/'artifacts/finish-check-20261027/icon-verification.json';out.parent.mkdir(parents=True,exist_ok=True);out.write_text(json.dumps(dict(changed=sorted(changed),restored_byte_for_byte=restored,ribbon_resources=len(used),ui_gear='approved GearUi20.png'),ensure_ascii=False,indent=2),encoding='utf-8')
print(f'PASS: {len(changed)} targeted symbol/font compositions, {len(restored)} PNGs restored byte for byte; original main paths preserved, approved templates unchanged, 53 ribbon resources including seven requested new icons, UI gear.')
