from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
root=Path(__file__).resolve().parents[1]
files=sorted((root/'src/ARV_Ribbon/Images').glob('*.png'))
files=[p for p in files if p.stem not in ('Start','Finish','WindowsViews')]
canvas=Image.new('RGB',(1100,((len(files)+4)//5)*140+45),'#f3f0f6');d=ImageDraw.Draw(canvas)
font=ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',13)
d.text((12,8),'ARV: 32 px on white / light grey / dark grey; 3x preview',font=font,fill='#57007F')
for i,p in enumerate(files):
 x=(i%5)*220+10;y=(i//5)*140+42;im=Image.open(p).convert('RGBA')
 for j,bg in enumerate(('#FFFFFF','#E6E6E6','#303030')):
  tile=Image.new('RGBA',(36,36),bg);tile.alpha_composite(im,(2,2));canvas.paste(tile.convert('RGB'),(x+j*38,y))
 tile=Image.new('RGBA',(96,96),'#FFFFFF');tile.alpha_composite(im.resize((96,96),Image.Resampling.NEAREST));canvas.paste(tile.convert('RGB'),(x+118,y))
 d.text((x,y+101),p.stem,font=font,fill='#57007F')
out=root/'docs/design/ICONS_STANDARD_20261026.png';canvas.save(out)
print(out)
