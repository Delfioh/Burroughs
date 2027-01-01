"""mai.py [file] : quali righe del motore non sono mai girate, sommando tutte le corse fatte finora. Senza argomenti l'elenco dei file; con un file, le sue righe.
Come si fa: 1) una copia del progetto, con Passed.txt messo in Burroughs.Formats/Passed.cs; 2) dotnet build viewer; 3) copre CARTELLA_BIN elenco.txt, che mette un segno a ogni riga;
4) si gioca con COPRE=nome.bin nell'ambiente (ogni venti secondi scrive ciò che ha visto); 5) qui. Variabile COPRE_IN: la cartella con elenco.txt e i .bin; PROGETTO: la cartella csharp."""
import os
C, V = os.environ.get('COPRE_IN', 'C:/Laboratorio/tmp/copre'), os.environ.get('PROGETTO', 'C:/Laboratorio/pocky/csharp')
import sys,glob,collections
seen=[open(f,'rb').read() for f in glob.glob(C + '/*.bin')]
hit=bytearray(200000)
for s in seen:
    for i,b in enumerate(s):
        if b: hit[i]=1
tot=collections.Counter();ok=collections.Counter();lines=collections.defaultdict(set)
meth=collections.defaultdict(lambda:[0,0])
for l in open(C + '/elenco.txt', encoding='utf8'):
    n,u,a,b,m=l.rstrip('\n').split('\t'); f=u.replace('\\', '/').split('/csharp/')[1]
    tot[f]+=1; k=(f,m); meth[k][0]+=1
    if hit[int(n)]: ok[f]+=1; meth[k][1]+=1
    else: lines[f].add(int(a))
if len(sys.argv)>1:
    f=sys.argv[1]; src=open(V + '/' + f,encoding='utf8').read().split('\n')
    for a in sorted(lines[f]): print(a,src[a-1].strip()[:170])
else:
    for f in sorted(tot,key=lambda f:tot[f]-ok[f],reverse=True)[:60]: print(f'{f:45}{ok[f]:6}/{tot[f]:<6}{100*ok[f]//tot[f]}%')
    print(sum(ok.values()),sum(tot.values()),sum(ok.values())/sum(tot.values()))
