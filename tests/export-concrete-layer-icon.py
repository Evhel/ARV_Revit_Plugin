from pathlib import Path
import xml.etree.ElementTree as ET
from PIL import Image,ImageDraw
root=Path(__file__).resolve().parents[1]
images=root/'src/ARV_Ribbon/Images'
star=Image.open(root/'assets/icon-standard-20261026/CreationStar.png').convert('RGBA')
polygons=[([(1.5,23.5),(13.5,23.5),(19.5,17.5),(30.5,17.5),(30.5,23.5),(19.5,23.5),(13.5,29.5),(1.5,29.5)],'#FFFFFF'), ([(1.5,21.5),(13.5,21.5),(19.5,15.5),(30.5,15.5),(30.5,17.5),(19.5,17.5),(13.5,23.5),(1.5,23.5)],'#AF70CD'), ([(1.5,16.5),(13.5,16.5),(19.5,10.5),(30.5,10.5),(30.5,15.5),(19.5,15.5),(13.5,21.5),(1.5,21.5)],'#C0ABD6')]
scale=8
im=Image.new('RGBA',(32*scale,32*scale));draw=ImageDraw.Draw(im)
svg=ET.Element('svg',{'xmlns':'http://www.w3.org/2000/svg','width':'32','height':'32','viewBox':'0 0 32 32'})
ET.SubElement(svg,'title').text='Бетонный слой из многослойной крыши с перепадом'
for points,fill in polygons:
 p=[(round(x*scale),round(y*scale)) for x,y in points]
 draw.polygon(p,fill=fill);draw.line(p+[p[0]],fill='#57007F',width=scale,joint='curve')
 ET.SubElement(svg,'path',{'d':'M'+' L'.join(f'{x} {y}' for x,y in points)+' Z','fill':fill,'stroke':'#57007F','stroke-width':'1','stroke-linejoin':'round'})
im=im.resize((32,32),Image.Resampling.LANCZOS)
for y in range(7):
 for x in range(7):
  c=star.getpixel((x,y))
  if c[3]:
   im.putpixel((x+2,y+2),c)
   ET.SubElement(svg,'path',{'data-approved-symbol':'CreationStar','d':f'M{x+2} {y+2}h1v1h-1Z','fill':'#%02X%02X%02X'%c[:3],'fill-opacity':str(c[3]/255),'stroke':'none'})
im.save(images/'ConcreteLayer.png');ET.indent(svg);ET.ElementTree(svg).write(images/'ConcreteLayer.svg',encoding='utf-8',xml_declaration=True)
assert im.size==(32,32) and im.getpixel((0,0))[3]==0
for y in range(7):
 for x in range(7):
  if star.getpixel((x,y))[3]:assert im.getpixel((x+2,y+2))==star.getpixel((x,y))
preview=Image.new('RGB',(480,126),'white')
for i,bg in enumerate(['#FFFFFF','#E6E6E6','#303030']):
 tile=Image.new('RGBA',(160,126),bg)
 for j,name in enumerate(['FoundationWaterproofing.png','ConcreteLayer.png','RebarHostColor.png']):
  icon=Image.open(images/name).convert('RGBA');tile.alpha_composite(icon,(5+j*51,4))
 tile.alpha_composite(im.resize((80,80),Image.Resampling.NEAREST),(40,42));preview.paste(tile.convert('RGB'),(i*160,0))
preview.save(root/'artifacts/concrete-layer-icon-preview.png')
print('PASS: 32px RGBA icon, editable SVG, exact approved creation star; 3-background preview')
