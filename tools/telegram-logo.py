"""Logo del bot Telegram (09/12/2026): il simbolo di favicon.svg su fondo #1B2440 pieno, rimpicciolito al 72% perche'
Telegram ritaglia la foto a cerchio. Uso: python tools/telegram-logo.py <uscita.jpg> <anteprima-tonda.png>
Il JPG va in src/DoveLoFanno.Server/Resources/telegram-bot.jpg e in site/public/logo-telegram.jpg."""
import math, sys
from PIL import Image, ImageDraw
SS=4; OUT=640; N=OUT*SS; U=N/64
S=0.72; CX,CY=32,33
def T(x,y): return ((CX+(x-CX)*S)*U, (CY+(y-CY)*S)*U)
img=Image.new('RGB',(N,N),'#1B2440'); d=ImageDraw.Draw(img)
def stamp(pts,w,col):
    r=w*S*U/2
    for a,b in zip(pts,pts[1:]):
        n=max(2,int(math.dist(a,b)/(r/4)))
        for i in range(n+1):
            x=a[0]+(b[0]-a[0])*i/n; y=a[1]+(b[1]-a[1])*i/n
            d.ellipse([x-r,y-r,x+r,y+r],fill=col)
# arco: A(20,21) -> B(38,31.4), r 12, large-arc 1, sweep 1
A=(20,21); B=(38,31.4); r=12
M=((A[0]+B[0])/2,(A[1]+B[1])/2); dx,dy=B[0]-A[0],B[1]-A[1]; L=math.hypot(dx,dy)
h=math.sqrt(r*r-(L/2)**2); px,py=-dy/L,dx/L
best=None
for s in (1,-1):
    c=(M[0]+s*h*px,M[1]+s*h*py)
    a0=math.atan2(A[1]-c[1],A[0]-c[0]); a1=math.atan2(B[1]-c[1],B[0]-c[0])
    sweep=(a1-a0)%(2*math.pi)   # angolo crescente = senso orario sullo schermo (sweep 1)
    if sweep>math.pi: best=(c,a0,sweep)
c,a0,sw=best
arc=[(c[0]+r*math.cos(a0+sw*i/200),c[1]+r*math.sin(a0+sw*i/200)) for i in range(201)]
P0,P1,P2,P3=B,(35,33.4),(32,35.5),(32,39)
bez=[tuple((1-t)**3*P0[k]+3*(1-t)**2*t*P1[k]+3*(1-t)*t*t*P2[k]+t**3*P3[k] for k in (0,1)) for t in [i/100 for i in range(101)]]
stamp([T(*p) for p in arc+bez],9,'#F2F4F7')
tri=[(25,45),(25,60),(39,52.5)]
d.polygon([T(*p) for p in tri],fill='#34C77B')
stamp([T(*p) for p in tri+[tri[0]]],3,'#34C77B')
img=img.resize((OUT,OUT),Image.LANCZOS)
img.save(sys.argv[1],quality=92)
# anteprima ritagliata a cerchio, come la mostra Telegram
m=Image.new('L',(OUT,OUT),0); ImageDraw.Draw(m).ellipse([0,0,OUT-1,OUT-1],fill=255)
bg=Image.new('RGB',(OUT,OUT),'white'); bg.paste(img,mask=m); bg.save(sys.argv[2])
