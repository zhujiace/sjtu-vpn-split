using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Campus {
    internal static class Art {
        static readonly BrushConverter converter=new BrushConverter();
        static Brush Ink(string hex) {
            var b=(Brush)converter.ConvertFromString("#"+hex); b.Freeze(); return b;
        }
        internal static DrawingImage Mark() {
            var group=new DrawingGroup();
            using (var d=group.Open()) {
                d.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(39,132,222),Color.FromRgb(31,63,169),62),null,new Rect(0,0,64,64),15,15);
                d.DrawGeometry(Ink("FFFFFF"),null,Geometry.Parse("M 9,20 L32,10 55,20 55,23 9,23 Z M12,26 H52 V48 H46 V35 A3,3 0 0 0 40,35 V48 H38 V35 A6,6 0 0 0 26,35 V48 H24 V35 A3,3 0 0 0 18,35 V48 H12 Z M9,50 H55 V54 H9 Z"));
                d.DrawEllipse(Ink("3F79CE"),null,new Point(32,17.5),2.25,2.25);
            }
            group.Freeze();
            return new DrawingImage(group);
        }
        private sealed class Scene {
            DrawingContext d;
            Random rand=new Random(23);
            void Box(string c, double x,double y,double w,double h) {
                d.DrawRectangle(Ink(c),null,new Rect(x,y,w,h));
            }
            void Oval(string c,double x,double y,double w,double h) {
                d.DrawEllipse(Ink(c),null,new Point(x,y),w,h);
            }
            void Fill(string c,string path) { d.DrawGeometry(Ink(c),null,Geometry.Parse(path)); }
            void Line(string c,double t,double x,double y,double x2,double y2) {
                d.DrawLine(new Pen(Ink(c),t),new Point(x,y),new Point(x2,y2));
            }
            void Cloud(double x,double y,double s) {
                d.PushTransform(new MatrixTransform(s,0,0,s,x,y));
                Fill("C5FFFFFF","M0 0 Q4 -6 14 -5 C13 -15 26 -22 36 -14 C42 -30 72 -26 73 -10 Q88 -13 90 -4 Q99 -3 101 0 Z");
                Box("C5FFFFFF",13,3,28,1.4);
                Box("C5FFFFFF",44,3,6,1.4);
                d.Pop();
            }
            void Bird(double x,double y,double s) {
                d.PushTransform(new MatrixTransform(s,0,0,s,x,y));
                Fill("597F9B","M0 0 Q5 0 7 3 Q10 -1 16 0 Q10 1 7 6 Q5 2 0 0 Z");
                d.Pop();
            }
            void Building(double x,double y,double w,int count) {
                Box("D3DEDE",x,y,w,254-y);
                Box("BDD2D7",x+w-4,y,4,254-y);
                Box("BDCFD3",x-2,y-3,w+4,3);
                Box("D3DEDE",x+4,y-6,w/2,3);
                for(int i=0;i<count;i++) {
                    Box("B2CBD3",x+3,y+5+8*i,w-10,4);
                    for(double j=8;j<w-6;j+=6) Box("D3DEDE",x+j,y+5+i*8,1.6,4);
                }
            }
            void Tree(double x,double y,double scale,string bright,string mid,string dark) {
                d.PushTransform(new MatrixTransform(scale,0,0,scale,x,y));
                Oval(dark,0,-43,23,25);
                for(int i=0;i<24;i++) {
                    double a=Math.PI*i/12;
                    var cy=Math.Cos(a)*22-49+rand.Next(-5,6);
                    var cx=Math.Sin(a)*19+rand.Next(-6,6);
                    Oval((cy>-40 || cx>12)?dark:mid,cx,cy,rand.Next(7,13),rand.Next(7,13));
                }
                for(int i=0;i<21;i++){
                    var cx=rand.Next(-21,13);
                    var cy=rand.Next(-72,-40);
                    if (cx*cx+(cy+55)*(cy+55)>522) continue;
                    Oval((cx+cy<-66)?bright:mid,cx,cy,rand.Next(4,11),rand.Next(4,10));
                }
                Fill("685D50","M-2 0 L-1.4 -25 -14 -40 -2 -30 0 -49 1.5 -32 13 -43 2 -28 2.3 0 Z");
                for(int j=0;j<11;j++) {
                    double lx=rand.Next(-25,23),ly=rand.Next(-68,-34);
                    Oval("7FFFFFF5",lx,ly,1.8,.8);
                }
                d.Pop();
            }
            void Arch(double x,double bottom,double height,double r) {
                d.PushTransform(new TranslateTransform(x,bottom-height+r));
                Oval("FAEDCC",0,0,r+4.2,r+4.2);
                Box("FAEDCC",-r-4.2,0,2*r+8.4,height-r);
                for(int k=0;k<=12;k++) {
                    double a=k*Math.PI/12;
                    Line("C58B68",.68,Math.Cos(a)*r,-Math.Sin(a)*r,Math.Cos(a)*(r+4.4),-Math.Sin(a)*(r+4.4));
                }
                Box("FFEFCA",-2.6,-r-5.3,5.2,5.6);
                Oval("784942",0,0,r,r);
                Box("784942",-r,0,2*r,height-r);
                Oval("A1C5AF",0,2,r-2,r-2);
                Box("A1C5AF",-r+2,2,2*r-4,height-r-2);
                Box("618F80",-r+2,9,2*r-4,height-r-9);
                Box("D3C5A4",-r+2,height-r-6,2*r-4,6);
                for(double j=-r+3;j<r-1;j+=2.6) Line("305458",.85,j,4,j,height-r);
                Box("355559",-r+1,5,2*r-2,1.5);
                Box("355559",-r+1,10,2*r-2,1);
                Box("355559",-r+1,height-r-3,2*r-2,1.5);
                Box("355559",-1,4,2,height-r-4);
                d.Pop();
            }
            void Gate() {
                // Red brick, stone and arched ironwork, centred on the avenue.
                Box("AF624E",0,230,448,24);
                Box("ECD5AC",0,229,448,3);
                Box("995E49",110,201,228,54);
                Box("D9845C",111,203,226,50);
                for(int i=0;i<12;i++) Box("B76A4C",111,205+4*i,226,.7);
                Box("884F3E",106,198,236,6);
                Box("F2D6A5",107,196,234,4);
                Box("93624A",104,194,240,2);
                Box("DA805E",170,178,108,77);
                for(int i=0;i<16;i++) {
                    Box("C37151",170,184+4*i,108,.65);
                    for(int j=0;j<8;j++) Box("C37151",171+j*13+6*(i%2),184+i*4,.65,4);
                }
                Arch(142,255,40,13.25);
                Arch(306,255,40,13.25);
                Arch(224,255,50.5,21.75);
                for (int i=0;i<4;i++) {
                    int x=new int[]{111,178,270,337}[i];
                    int y=(i==1 || i==2)?179:192;
                    Box("9E5A45",x-8,y,17,255-y);
                    Box("CB7252",x-7,y,12,255-y);
                    for(int j=y;j<250;j+=4) Box("A95C41",x-7,j,12,.6);
                    Box("F9E4B9",x-6,y,2.8,255-y);
                    Box("E6BD8C",x+3,y,1.5,255-y);
                    Box("F5DBAC",x-8,y+5,16,3.5);
                    Box("F5DBAC",x-8,240,16,13);
                    Box("C99E7B",x-9,249,18,6);
                    Box("F6D3A0",x-10,252,20,3);
                    Box("934735",x-9,y,18,2);
                    Box("F1D5A3",x-10,y-3,20,4);
                    Box("925541",x-11,y-5,22,2);
                    Box("FDE3B1",x-6,y-9,12,4);
                    Oval("E6B580",x,y-11,3.8,3.8);
                    Oval("FFDF9C",x-1,y-12,2,2);
                }
                Box("974E3D",179,178,90,5);
                Box("FAE1AE",179,177,90,3);
                Fill("C67555","M179 177 L179 171 Q200 170 212 159 L236 159 Q248 170 269 171 L269 177 Z");
                Fill("873F36","M176 172 L176 169 Q197 167 210 157 L238 157 Q251 167 272 169 L272 172 Q248 171 237 161 L211 161 Q200 171 176 172 Z");
                Fill("FDE5B0","M177 175 L177 171 Q197 170 211 160 L237 160 Q251 170 271 171 L271 175 Q250 174 236 164 L212 164 Q198 174 177 175 Z");
                Box("A75F45",207,155.5,34,3);
                Box("F5D8A9",209,153,30,3);
                Oval("F9E5B8",224,170,6.5,6.5);
                Oval("96553C",224,170,4.5,4.5);
                Oval("F5D8A9",224,170,2,2);
                Box("F7DDAA",187,182,74,15);
                Box("714136",188.5,183.5,71,12);
                var type=new Typeface("Microsoft YaHei UI");
                for(int j=0;j<6;j++) {
                    var letter=new FormattedText("上海交通大学"[j].ToString(),CultureInfo.GetCultureInfo("zh-CN"),
                        FlowDirection.LeftToRight,type,9,Ink("FFECAB"),1.0);
                    d.DrawText(letter,new Point(191+j*11.5,183.1));
                }
                Line("8B785F",1,224,153,224,126);
                Oval("D99657",224,126,1.4,1.4);
                Fill("E34937","M224 127 C231 123 237 132 246 127 L244 138 C237 143 231 134 224 138 Z");
                Fill("BD3C30","M233 128 Q237 131 241 129 L239 139 Q236 138 232 137 Z");
            }
            internal DrawingImage Draw() {
                var group=new DrawingGroup();
                using (d=group.Open()) {
                    d.PushClip(new RectangleGeometry(new Rect(0,0,448,274)));
                    var sky=new LinearGradientBrush(new GradientStopCollection {
                        new GradientStop(Color.FromRgb(208,232,255),0),new GradientStop(Color.FromRgb(222,242,255),.45),
                        new GradientStop(Color.FromRgb(255,242,213),.86) },new Point(0,0),new Point(0,1));
                    d.DrawRectangle(sky,null,new Rect(0,0,448,274));
                    Oval("48FFF9DB",355,139,43,43);
                    Oval("80FFFAE5",355,139,34,34);
                    Oval("FFE2A1",355,139,26,26);
                    Cloud(-33,99,.92); Cloud(49,144,.9); Cloud(304,162,.66); Cloud(380,114,1.1); Cloud(96,173,.45);
                    Bird(99,113,.87);Bird(118,100,.58);Bird(77,123,.47);Bird(304,94,.65);Bird(318,86,.5);
                    Building(9,165,52,8); Building(65,190,43,6); Building(348,201,70,6); Building(377,156,29,9);
                    Building(402,174,51,7); Building(134,185,32,6);
                    for(int i=-2;i<25;i++) Oval("8EB8A8",i*20,222,23,rand.Next(14,24));
                    Tree(76,248,1.07,"AECF74","86B675","649F79");
                    Tree(371,248,1.15,"D4D988","93B668","6C9F69");
                    Gate();
                    Box("DFC9A5",0,255,448,19);
                    Box("F0E0C6",0,258,448,16);
                    Fill("FFF1D6","M196 255 L252 255 312 274 136 274 Z");
                    Fill("BDD1B1","M0 258 H137 L98 274 H0 Z M448 258 H311 L350 274 H448 Z");
                    for(int i=0;i<7;i++) {
                        Line("C5B59F",.6,rand.Next(152,271),259+i*2,rand.Next(272,310),259+i*2);
                    }
                    Tree(48,257,1.18,"B3CD6B","77A955","487E61");
                    Tree(406,255,1.16,"B4CF75","6DAD6C","427D66");
                    Tree(1,261,1.58,"8DC094","4D967D","266A63");
                    Tree(452,262,1.51,"90C784","569F74","286F65");
                    for(int edge=0;edge<2;edge++) {
                        d.PushTransform(new MatrixTransform(edge==0?1:-1,0,0,1,edge*448,0));
                        for(int i=0;i<8;i++){
                            Oval("77A856",i*13,249,14,rand.Next(7,14));
                            Oval("498762",i*13,255,14,rand.Next(7,13));
                            if(i<6) Oval("367567",i*13,261,17,rand.Next(10,16));
                        }
                        for(int j=0;j<32;j++) Oval(j%2==0?"F7DA86":"FFA377",rand.Next(5,95),rand.Next(246,257),1.5,1);
                        Fill("E5D0A9","M0 264 H102 L114 255 H119 L103 270 H0 Z");
                        d.Pop();
                    }
                    var mist=new LinearGradientBrush(Color.FromArgb(0,245,248,252),Color.FromRgb(245,248,252),90);
                    d.DrawRectangle(mist,null,new Rect(0,255,448,19));
                    d.Pop();
                }
                group.Freeze(); return new DrawingImage(group);
            }
        }
        internal static DrawingImage Landscape() { return new Scene().Draw(); }
    }
}
