"""pezzi.py code.bin CARTELLA_VISORE : i ritagli e i posti dell'interfaccia che il gioco nomina nel codice e noi no.
Le funzioni del gioco prendono il foglio e il numero in chiaro: disegna 0x002BF460 (strato, foglio, numero), disegna un gruppo 0x002BF558, dà un posto 0x002BF6D0 (foglio, numero).
Qui si segue a mano il valore dei registri e si cerca lo stesso numero nei nostri .cs. Sopra il mille il numero è "mille per texture". 0x002B88C4 fa le zone da toccare col pennino: non conta.
Per quelli sopra il mille bisogna poi tradurre (SpriteSheet.Numbered): in commandmenu noi usiamo il numero nel foglio, e risultano tutti assenti anche se ci sono.
Un numero trovato non prova niente (può essere di un altro foglio); uno NON trovato va guardato. Il 31/12 ne sono usciti: la pagina "Details" di Mido, la fascia "Result / 1st / 2nd" delle fusioni, "None" fra le abilità future."""
import struct,re,collections,glob,sys
from capstone import *
FOGLI={14:'messagewindow',21:'battlelow',25:'partypanel',26:'status',29:'commandmenu',30:'sortmenu',36:'fusion',40:'levelupresult',41:'quest',43:'shop',45:'event',47:'config',48:'playlog',54:'saveload'}
d=open(sys.argv[1],'rb').read(); B=0x100000; md=Cs(CS_ARCH_ARM,CS_MODE_ARM); md.skipdata=True
R={}; chiesti=collections.defaultdict(list)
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
        if f in FOGLI and isinstance(n,int) and 0<=n<0x1800: chiesti[(FOGLI[f],n,'gruppo' if t==0x2BF558 else 'posto' if t==0x2BF6D0 else 'disegno')].append(i.address)
        for k in('r0','r1','r2','r3','ip','lr'): R[k]=None
        continue
    if m.startswith(('push','.byte')): R={}
    if m[0]!='b' and not m.startswith(('str','cmp','tst','cmn','vstr','stm','push','nop')):
        R[o.split(',')[0]]=None
        if m.startswith(('ldrd','ldm')): R={k:v for k,v in R.items() if k not in o}
nostro=' '.join(re.sub(r'//.*','',open(f,encoding='utf-8-sig').read()) for f in glob.glob(sys.argv[2]+'/*.cs'))
numeri=set(map(int,re.findall(r'(?<![\w.])\d{1,4}(?![\w.]|\.\d)',nostro)))|{int(x,16) for x in re.findall(r'0x([0-9A-Fa-f]{3})\b',nostro)}
print(len(chiesti),'pezzi chiesti dal gioco')
for (f,n,come),v in sorted(chiesti.items()):
    if n not in numeri and (come!='gruppo' or n>=1000): print(f'{f} {n} (0x{n:X}) {come}:',' '.join(f'0x{a:08X}' for a in v[:4]))
