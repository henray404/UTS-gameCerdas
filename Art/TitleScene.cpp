// Offline art plates, never linked into Unity. Build: c++ -std=c++17 -O2 TitleScene.cpp -o title
// Run in a scratch folder, then: ffmpeg -i Cover.tga -vf scale=1600:900:flags=lanczos Cover.png
//                               ffmpeg -i Watcher.tga -vf scale=512:800:flags=lanczos Watcher.png
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <fstream>
#include <initializer_list>
#include <random>
#include <vector>
using namespace std;
using Ink = uint32_t;
struct Point { double x, y; };
constexpr Ink black=0x060d12, gold=0xffc275, ember=0xf65026;
constexpr int samples=2;
mt19937 rng(62891);
double rnd() { return rng()/4294967296.; }
double sat(double t) { return clamp(t,0.,1.); }
Ink mix(Ink a, Ink b, double t) {
    t=sat(t);
    Ink c=0xff000000;
    for (int shift : {0,8,16}) {
        double u=(a>>shift)&255, v=(b>>shift)&255;
        c|=Ink(u+(v-u)*t+.5)<<shift;
    }
    return c;
}
struct Plate {
    int w,h;
    vector<Ink> pixels;
    Plate(int width,int height):w(width*samples),h(height*samples),pixels(w*h){}
    void save(const char* path) {
        ofstream f(path,ios::binary);
        uint8_t header[18]={0,0,2};
        header[12]=w&255; header[13]=w>>8; header[14]=h&255; header[15]=h>>8;
        header[16]=32; header[17]=40;
        f.write(reinterpret_cast<char*>(header),18);
        for (Ink c:pixels) for (int k:{0,8,16,24}) f.put(char(c>>k));
        if (!f) throw runtime_error(path);
    }
    void poly(Ink c, initializer_list<Point> vertices) {
        double low=h, high=0;
        for (auto p:vertices) { low=min(low,p.y);high=max(high,p.y); }
        vector<double> edges; edges.reserve(vertices.size());
        for(int j=max(0,int(low*samples));j<min(h,int(high*samples));j++) {
            double y=(j+.5)/samples; edges.clear();
            Point a=*(vertices.end()-1);
            for(Point b:vertices) {
                if((a.y>y)!=(b.y>y))edges.push_back(a.x+(y-a.y)*(b.x-a.x)/(b.y-a.y));
                a=b;
            }
            sort(edges.begin(),edges.end());
            for(size_t k=1;k<edges.size();k+=2){
                int left=clamp(int(edges[k-1]*samples+.5),0,w), right=clamp(int(edges[k]*samples+.5),0,w);
                fill(pixels.begin()+j*w+left,pixels.begin()+j*w+right,0xff000000|c);
            }
        }
    }
    void rect(Ink c,double x,double y,double a,double b) {poly(c,{{x,y},{x+a,y},{x+a,y+b},{x,y+b}});}
    void stroke(Ink c,Point a,Point b,double width,double end=0) {
        double len=max(.001,hypot(b.x-a.x,b.y-a.y))*2, dx=(b.y-a.y)/len,dy=(a.x-b.x)/len;
        poly(c,{{a.x+width*dx,a.y+width*dy},{a.x-width*dx,a.y-width*dy},{b.x-end*dx,b.y-end*dy},{b.x+end*dx,b.y+end*dy}});
    }
    void glow(double x,double y,double r,Ink c,double strength) {
        for(int j=max(0,int((y-r)*samples));j<min(h,int((y+r)*samples));j++)
            for(int i=max(0,int((x-r)*samples));i<min(w,int((x+r)*samples));i++) {
                double d=sat(1-hypot(i/double(samples)-x,j/double(samples)-y)/r);
                auto &p=pixels[j*w+i]; if(p) p=mix(p,c,d*d*strength);
            }
    }
    void limb(Point p,double len,double angle,double width,int depth,Ink color) {
        Point q={p.x+cos(angle)*len,p.y+sin(angle)*len};
        stroke(color,p,q,width,width*.68);
        if(depth<=0) return;
        limb(q,len*(.65+rnd()*.23),angle+rnd()*.7-.35,width*.70,depth-1,color);
        limb(q,len*(.45+rnd()*.35),angle+(rnd()<.5?-1:1)*(.45+rnd()*.85),width*.45,depth-1,color);
    }
};
// Smoothed, seeded paper grain and long bands of drifting cloud.
double noise(double x,double y){
    static double grid[256][256]; static bool ready=false;
    if(!ready){ for(auto &row:grid) for(auto &v:row) v=rnd()-.5; ready=true; }
    int a=int(x)&255,b=int(y)&255; double u=x-floor(x),v=y-floor(y);
    u=u*u*(3-2*u);v=v*v*(3-2*v);
    return (1-v)*((1-u)*grid[a][b]+u*grid[(a+1)&255][b])+v*((1-u)*grid[a][(b+1)&255]+u*grid[(a+1)&255][(b+1)&255]);
}
void tower(Plate& p,double x,double y,double w,double peak,int rows) {
    double r=w/2;
    p.rect(0x192730,x-r,y,w,650-y);
    p.rect(0x101a23,x+3,y,r-3,650-y);
    for(double j=y+3;j<650;j+=4)p.rect(0x0f1b23,x-r,j,w,1);
    for(double u:{x-r,x+r-3})p.rect(0x354041,u,y,3,650-y);
    p.poly(black,{{x-r-12,y+8},{x,peak},{x+r+12,y+8}});
    p.poly(0x1c252b,{{x-r-6,y+8},{x,peak+6},{x-4,y+8}});
    p.stroke(0x98604a,{x-r-13,y+8},{x,peak-3},3,1);
    p.stroke(black,{x,peak+10},{x,peak-40},5);
    p.rect(black,x-7,peak-15,14,2);
    p.rect(0x090e14,x-r-6,y+6,w+12,6);
    for(int i=0;i<rows;i++) {
        double top=y+24+i*57;
        p.rect(black,x-r,top+38,w,5);
        for(double u=x-r+13;u<x+r-12;u+=32){
            Ink lamp=rnd()>.61 ? (rnd()>.52?gold:0xd56538) : 0x29383f;
            p.rect(black,u-4,top-4,22,35);p.rect(lamp,u,top,14,26);
            p.rect(black,u+6,top,2,26);p.rect(black,u,top+9,14,2);
            if(lamp!=0x29383f)p.glow(u+7,top+12,38,0xfb702c,.37);
        }
    }
}
void estate(){
    Plate p(1600,900);
    for(int j=0;j<p.h;j++)for(int i=0;i<p.w;i++){
        double x=i/double(samples), y=j/double(samples);
        double d=hypot(x-1052,y-335), n=noise(x/176,y/53)+.36*noise(x/67,y/15)+.12*noise(x/42,y/5);
        Ink sky=mix(0x09212f,0x73908a,(y-10)/620+n*.4);
        sky=mix(sky,0xe79761,(1-d/545)*.92+n*.25);
        if(d<228) sky=mix(0xffdb93,0xe45432,y/550+n*.27+.25*noise(x/20,y/20));
        p.pixels[j*p.w+i]=mix(sky,0x4e595b,n*.46);
    }
    for(int i=0;i<430;i++)p.rect(0xe7c49c,rnd()*1600,rnd()*285,rnd()*1.6,1);
    for(int i=0;i<17;i++){
        double x=800+rnd()*440,y=115+rnd()*145,a=3+rnd()*12;
        p.stroke(black,{x,y},{x-a,y-a*.57},a*.25); p.stroke(black,{x,y},{x+a*.87,y-a*.82},a*.27);
    }
    for(int row=0;row<3;row++)for(int i=0;i<135;i++) {
        double x=rnd()*1600,y=595+row*41,h=85+rnd()*190+abs(x-1030)*.33;
        Ink col=mix(0x536366,0x13242c,.32*row+.26*rnd());
        p.stroke(col,{x,y},{x,y-h},h*.036);
        for(int j=0;j<100;j++) {
            double t=rnd();int s=rnd()<.5?1:-1;
            p.stroke(col,{x,y-h+t*h},{x+s*h*t*(.05+.15*rnd()),y-h+t*h+h*(.02+.09*rnd())},2+h*.08*t);
        }
    }
    p.rect(black,868,319,25,125);p.rect(black,861,312,39,11);
    p.rect(black,1094,265,19,155);p.rect(black,1090,260,27,8);
    tower(p,1013,420,430,299,3);tower(p,873,404,98,319,3);
    tower(p,1169,360,98,199,4);tower(p,1009,365,132,239,4);
    p.rect(black,969,536,80,108); p.rect(0x5f3730,983,546,51,82);
    p.rect(gold,990,554,36,74); p.rect(0x3b251f,994,554,27,74);
    p.poly(black,{{948,550},{1010,502},{1070,550}});p.rect(black,947,546,124,8);
    p.glow(1009,597,106,0xff763c,.58);
    for(int k=0;k<2;k++) {
        double x=k?1301:740;
        p.limb({x,688},115,k?-1.5:-1.9,38,10,0x0b181d);
    }
    for(int i=0;i<1600;i++){
        double y=616+abs(i-1010)*.22+noise(i/54.,2)*34; p.rect(0x0a161e,i,y,1,920-y);
    }
    for(int i=0;i<26;i++){
        double t=i/26.,y=612+320*t*t,r=36+168*t*t,x=1008-56*t*t;
        p.rect(0x151c20,x-r,y,r*2,26);p.rect(mix(0xe39a62,0x354349,t),x-r,y,r*2,1+6*t);
        for(int j=0;j<20;j++)p.rect(0x202729,x-r+rnd()*r*2,y+rnd()*t*4,2+rnd()*8,1);
    }
    for(double side:{-1.,1.}){
        for(int i=0;i<42;i++){
            double t=i/42., x=1004+side*(138+550*t),y=682+200*t;
            p.stroke(black,{x,y},{x,y-74-125*t},7,5);
            p.stroke(black,{x,y-66-125*t},{x,y-94-130*t},14);
        }
        for(double y:{625.,654.})p.stroke(black,{1004+side*138,y},{1004+side*685,y+76},5,12);
        double x=1004+side*141;
        p.rect(black,x-15,574,30,137);p.rect(0x273238,x-21,565,42,12);
        p.rect(black,x-13,527,26,39);p.rect(gold,x-9,533,18,26);p.rect(black,x-1,533,2,26);
        p.poly(black,{{x-22,530},{x,505},{x+22,530}});p.glow(x,546,128,0xf26321,.65);p.glow(x,546,40,0xffbe68,.7);
    }
    for(int i=0;i<10;i++)p.limb({440+rnd()*250,900},130+rnd()*100,-1.55+rnd()*.38,35+rnd()*50,10,0x071217);
    for(int i=0;i<4;i++)p.limb({1600,780},170+rnd()*105,-1.86,58,10,0x071217);
    for(int i=0;i<2400;i++){
        double x=rnd()*1600,y=666+rnd()*250;
        if(abs(x-958)<50+(y-614)*.62)continue;
        p.stroke(black,{x,y+45},{x+40*rnd()-20,y-64*rnd()},5+rnd()*11);
    }
    for(int j=0;j<p.h;j++)for(int i=0;i<p.w;i++){
        auto& c=p.pixels[j*p.w+i];double x=i/double(samples), y=j/double(samples);
        double mist=sat(1-abs(y-633)/159)*(.19+noise(x/198,y/25)*.33+noise(x/57,y/7)*.08);
        c=mix(c,0x9db9b1,mist);
        c=mix(c,0x071014,max(.99-sat((x-297)/515),sat((y-735)/245)));
        double dust=rnd()-.5;
        c=mix(c,dust<0?0:0xe2c898,abs(dust)*(x>540?.15:.054));
    }
    p.save("Cover.tga");
}
void watcher(){
    Plate p(512,800);
    // The antlers are cut into the moonlight. The rest disappears into the edge of the frame.
    p.poly(black,{{0,800},{116,556},{154,510},{211,399},{243,317},{333,290},{381,423},{474,455},{512,496},{512,800}});
    for(int i=0;i<95;i++) {
        double x=133+rnd()*299, y=443+abs(x-286)*.58+rnd()*82;
        p.stroke(i%3?black:0x112027,{x,y},{x-80+rnd()*130,y+350},rnd()*21);
    }
    p.poly(black,{{183,259},{199,193},{302,161},{373,205},{397,352},{315,453},{246,452},{229,371}});
    p.poly(0x263335,{{177,246},{222,192},{309,178},{346,229},{298,307},{267,388},{218,345}});
    p.poly(0x0c181d,{{241,219},{305,182},{348,215},{301,298},{267,388}});
    for(double s:{-1.,1.}){
        double x=248+s*51;
        Point joint={x+s*84,153};
        p.stroke(black,{x,241},joint,48,32);p.stroke(black,joint,{x+s*125,59},34,12);
        p.stroke(black,{x+s*124,61},{x+s*109,4},13);
        p.stroke(black,{x+s*93,130},{x+s*161,96},19);
        p.stroke(black,{x+s*64,179},{x+s*61,88},19);
        p.stroke(black,{x+s*50,196},{x+s*4,111},16);
        p.stroke(0x434443,{x+s*68,155},{x+s*120,55},3);
        Point eye={243+s*32,267-s*10};
        p.stroke(black,eye,{eye.x+s*33,eye.y-23},40,25);
        p.glow(eye.x,eye.y,36,ember,.86);p.rect(0xffc278,eye.x-3,eye.y-7,6,14);
    }
    for(int i=0;i<9;i++)p.stroke(0x495253,{224.+i*7,324.-i*2},{256.+i*4,378.+rnd()*57},3+rnd()*3);
    p.save("Watcher.tga");
}
int main() { estate(); watcher(); }
