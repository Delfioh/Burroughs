"""unused_pieces.py code.bin VIEWER_FOLDER : the interface pieces and places that the game names in its code and the viewer does not.
The game's functions take sheet and number as plain values: 0x002BF460 draws (layer, sheet, number), 0x002BF558 draws a group, 0x002BF6D0 gives a place (sheet, number).
Here the value of the registers is followed by hand and the same number is looked for in the .cs files. Above a thousand the number is "a thousand per texture". 0x002B88C4 makes the areas to touch with the stylus and does not count.
Those above a thousand must then be translated (SpriteSheet.Numbered): for commandmenu the viewer uses the number in the sheet, so they all look missing even when they are there.
A number that is found proves nothing, because it may belong to another sheet. One that is NOT found should be looked at."""
from capstone import *
SHEETS={14:'messagewindow',21:'battlelow',25:'partypanel',26:'status',29:'commandmenu',30:'sortmenu',36:'fusion',40:'levelupresult',41:'quest',43:'shop',45:'event',47:'config',48:'playlog',54:'saveload'}
d=open(sys.argv[1],'rb').read(); B=0x100000; md=Cs(CS_ARCH_ARM,CS_MODE_ARM); md.skipdata=True
R={}; asked=collections.defaultdict(list)
for i in md.disasm(d[:0x304000],B):
    m,o=i.mnemonic,i.op_str; x=re.fullmatch(r'(\w+), #(-?0x\w+|-?\d+)',o)
    if m in('mov','movw') and x: R[x[1]]=int(x[2],0); continue
    if m=='mov' and re.fullmatch(r'\w+, \w+',o): a,b=o.split(', '); R[a]=R.get(b); continue
    x=re.fullmatch(r'(\w+), \[pc, #(-?\w+)\]',o)
    if m=='ldr' and x: a=i.address+8+int(x[2],0)-B; R[x[1]]=struct.unpack_from('<I',d,a)[0] if 0<=a<len(d)-4 else None; continue
    x=re.fullmatch(r'(\w+), (\w+), #(0x\w+|\d+)',o)
    if m=='add' and x: R[x[1]]=R[x[2]]+int(x[3],0) if isinstance(R.get(x[2]),int) else None; continue
    if m=='bl' and o[0]=='#':
        t=int(o[1:],16); r=[R.get(f'r{k}') for k in range(3)]
        f,n=(r[1],r[2]) if t in(0x2BF460,0x2BF558) else (r[0],r[1]) if t==0x2BF6D0 else (None,None)
        if f in SHEETS and isinstance(n,int) and 0<=n<0x1800: asked[(SHEETS[f],n,'group' if t==0x2BF558 else 'place' if t==0x2BF6D0 else 'drawing')].append(i.address)
        for k in('r0','r1','r2','r3','ip','lr'): R[k]=None
        continue
    if m.startswith(('push','.byte')): R={}
    if m[0]!='b' and not m.startswith(('str','cmp','tst','cmn','vstr','stm','push','nop')):
        R[o.split(',')[0]]=None
        if m.startswith(('ldrd','ldm')): R={k:v for k,v in R.items() if k not in o}
ours=' '.join(re.sub(r'//.*','',open(f,encoding='utf-8-sig').read()) for f in glob.glob(sys.argv[2]+'/*.cs'))
numbers=set(map(int,re.findall(r'(?<![\w.])\d{1,4}(?![\w.]|\.\d)',ours)))|{int(x,16) for x in re.findall(r'0x([0-9A-Fa-f]{3})\b',ours)}
print(len(asked),'pieces asked by the game')
for (f,n,how),v in sorted(asked.items()):
    if n not in numbers and (how!='group' or n>=1000): print(f'{f} {n} (0x{n:X}) {how}:',' '.join(f'0x{a:08X}' for a in v[:4]))
