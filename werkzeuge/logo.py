import cairocffi as cairo, math, sys, io

ROT1=(0.87,0.14,0.21); ROT2=(0.58,0.04,0.11); ROTD=(0.70,0.07,0.14)
BLAU=(0.05,0.42,0.80)

def rrect(c,x,y,w,h,r):
    c.new_sub_path()
    c.arc(x+w-r,y+r,r,-math.pi/2,0); c.arc(x+w-r,y+h-r,r,0,math.pi/2)
    c.arc(x+r,y+h-r,r,math.pi/2,math.pi); c.arc(x+r,y+r,r,math.pi,1.5*math.pi); c.close_path()

def poly(c,pts):
    c.move_to(*pts[0])
    for p in pts[1:]: c.line_to(*p)
    c.close_path()

def lerp(p,q,t): return (p[0]+(q[0]-p[0])*t, p[1]+(q[1]-p[1])*t)
def add(p,v): return (p[0]+v[0],p[1]+v[1])

def paket(c, cx, top, w, d, h, band=True):
    A=(cx,top); B=(cx+w,top+d); C=(cx,top+2*d); D=(cx-w,top+d)
    H=(0,h)
    poly(c,[A,B,C,D]); c.set_source_rgb(1,1,1); c.fill()
    poly(c,[D,C,add(C,H),add(D,H)]); c.set_source_rgb(0.92,0.93,0.94); c.fill()
    poly(c,[C,B,add(B,H),add(C,H)]); c.set_source_rgb(0.78,0.80,0.84); c.fill()
    if band:
        # Klebeband: über den Deckel (parallel A->B) und an der rechten Seite hinunter
        t=0.16
        m1a=lerp(A,D,0.5-t/2); m1b=lerp(A,D,0.5+t/2)
        m2a=lerp(B,C,0.5-t/2); m2b=lerp(B,C,0.5+t/2)
        poly(c,[m1a,m2a,m2b,m1b]); c.set_source_rgb(*ROT1); c.fill()
        poly(c,[m2a,add(m2a,H),add(m2b,H),m2b]); c.set_source_rgb(*ROTD); c.fill()
    return add(C,H)  # unterer vorderer Punkt

def fach(c, x, y, w, h, farbe, detail=True):
    # Ablagefach: weiße Schale mit farbigem Rand
    rrect(c,x,y,w,h,h*0.28); c.set_source_rgb(1,1,1); c.fill()
    rrect(c,x+w*0.12,y+h*0.22,w*0.76,h*0.30 if detail else h*0.56,h*0.12); c.set_source_rgb(*farbe); c.fill()

def pfeil(c, p0, p1, lw, kopf):
    ang=math.atan2(p1[1]-p0[1], p1[0]-p0[0])
    ende=(p1[0]-math.cos(ang)*kopf*0.8, p1[1]-math.sin(ang)*kopf*0.8)
    c.set_line_width(lw); c.set_line_cap(cairo.LINE_CAP_ROUND)
    c.move_to(*p0); c.line_to(*ende); c.set_source_rgb(1,1,1); c.stroke()
    l=(p1[0]+math.cos(ang+2.5)*kopf, p1[1]+math.sin(ang+2.5)*kopf)
    r=(p1[0]+math.cos(ang-2.5)*kopf, p1[1]+math.sin(ang-2.5)*kopf)
    poly(c,[p1,l,r]); c.fill()

def zeichne(size, einfach=False):
    S=cairo.ImageSurface(cairo.FORMAT_ARGB32,size,size); c=cairo.Context(S)
    c.scale(size/256,size/256)
    rrect(c,6,6,244,244,52)
    g=cairo.LinearGradient(0,6,0,250); g.add_color_stop_rgb(0,*ROT1); g.add_color_stop_rgb(1,*ROT2)
    c.set_source(g); c.fill_preserve()
    hl=cairo.LinearGradient(0,6,0,120); hl.add_color_stop_rgba(0,1,1,1,0.16); hl.add_color_stop_rgba(1,1,1,1,0)
    c.set_source(hl); c.fill()
    if not einfach:
        unten=paket(c,128,30,62,31,44)
        # Verzweigung
        c.set_line_width(12); c.set_line_cap(cairo.LINE_CAP_ROUND); c.set_source_rgb(1,1,1)
        knoten=(128,unten[1]+20)
        c.move_to(128,unten[1]+6); c.line_to(*knoten); c.stroke()
        pfeil(c,knoten,(84,186),12,17)
        pfeil(c,knoten,(172,186),12,17)
        fach(c,40,196,76,32,ROT1)
        fach(c,140,196,76,32,BLAU)
    else:
        unten=paket(c,128,28,72,36,52,band=True)
        c.set_line_width(20); c.set_line_cap(cairo.LINE_CAP_ROUND); c.set_line_join(cairo.LINE_JOIN_ROUND)
        c.set_source_rgb(1,1,1)
        c.move_to(78,192); c.line_to(128,unten[1]+12); c.line_to(178,192); c.stroke()
        fach(c,28,192,92,42,ROT1,detail=False)
        fach(c,136,192,92,42,BLAU,detail=False)
    return S

def png(S):
    b=io.BytesIO(); S.write_to_png(b); return b.getvalue()

if __name__=='__main__':
    from PIL import Image
    out=sys.argv[1]
    groessen=(256,128,64,48,40,32,24,20,16)
    bilder=[Image.open(io.BytesIO(png(zeichne(s, einfach=(s<=32))))).convert('RGBA') for s in groessen]
    bilder[0].save(out+'/app.ico', sizes=[(i.width,i.height) for i in bilder], append_images=bilder[1:])
    zeichne(512).write_to_png(out+'/logo-512.png')
    zeichne(96).write_to_png(out+'/logo.png')
    blatt=Image.new('RGBA',(820,300),(245,246,248,255)); x=20
    for s in (256,128,64,48,32,24,16):
        im=Image.open(io.BytesIO(png(zeichne(s, einfach=(s<=32))))); blatt.paste(im,(x,280-s-10),im); x+=s+20
    # zusätzlich auf dunklem Grund (Taskleiste)
    dunkel=Image.new('RGBA',(160,60),(32,32,32,255)); xx=8
    for s in (48,32,24,16):
        im=Image.open(io.BytesIO(png(zeichne(s, einfach=(s<=32))))); dunkel.paste(im,(xx,(60-s)//2),im); xx+=s+8
    blatt.paste(dunkel,(640,20))
    blatt.save(out+'/vorschau.png')
