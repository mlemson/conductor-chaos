using System.Collections.Generic;
using UnityEngine;
using static ConductorChaos.UI.Depot.ModelRailway;

namespace ConductorChaos.UI.Depot
{
    // Dimensions in map units. Palette ramps from Docs/References/palette.json.
    internal sealed class RailwayScenery
    {
        const int Wood = 0x814C32, Beam = 0x593323, Gold = 0xF6BC33, Red = 0xDA523F, Cream = 0xFDEEDC;
        const int Slate = 0x34465C, Steel = 0x81878C, Glass = 0x83C2EB, Pine = 0x395251, Snow = 0xFDF2EB;
        const int Meadow = 0xADBC4A, Moss = 0x6B7F38, Rock = 0x8187B4, Sand = 0xFBB76B, Rust = 0xA54C49;
        readonly List<Vector3> vertices = new();
        readonly List<Color32> colors = new();
        readonly Dictionary<int, Color> palette = new();
        readonly System.Random random = new(281);
        static readonly Vector3 Up = Vector3.up;
        static readonly Vector3 Sun = new Vector3(-.5f, .84f, -.3f).normalized;
        internal static readonly Vector3 Hub = new(-283, 62, -165);

        // One orthographic depth bake for this little unlit world. No scene lights, shadow
        // casters or renderer-feature changes. Encode 1.5 units per texel value, from -90 up.
        internal const int AtlasWidth = 1408, AtlasHeight = 1152;
        internal byte[] BakeDepth()
        {
            var map = new byte[AtlasWidth*AtlasHeight];
            Vector3 Project(Vector3 p) => new(p.x + p.y*.61f + AtlasWidth/2, p.z + p.y*.34f + AtlasHeight/2, p.y);
            for (int i=0;i<vertices.Count;i+=3)
            {
                var a=Project(vertices[i]); var b=Project(vertices[i+1]); var c=Project(vertices[i+2]);
                float det=(b.y-c.y)*(a.x-c.x)+(c.x-b.x)*(a.y-c.y);
                if (Mathf.Abs(det)<.01f) continue;
                int left=Mathf.Max(0,Mathf.CeilToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x))));
                int top=Mathf.Max(0,Mathf.CeilToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y))));
                int right=Mathf.Min(AtlasWidth-1,(int)Mathf.Max(a.x,Mathf.Max(b.x,c.x)));
                int bottom=Mathf.Min(AtlasHeight-1,(int)Mathf.Max(a.y,Mathf.Max(b.y,c.y)));
                for(int y=top;y<=bottom;y++)
                for(int x=left;x<=right;x++)
                {
                    float u=((b.y-c.y)*(x-c.x)+(c.x-b.x)*(y-c.y))/det;
                    float v=((c.y-a.y)*(x-c.x)+(a.x-c.x)*(y-c.y))/det;
                    if(u<0 || v<0 || u+v>1.00001f) continue;
                    int at=y*AtlasWidth+x;
                    float h=60+(u*a.z+v*b.z+(1-u-v)*c.z)/1.5f;
                    if(h>map[at]) map[at]=(byte)h;
                }
            }
            return map;
        }

        internal Texture2D ShadowTexture()
        {
            var tex = new Texture2D(AtlasWidth,AtlasHeight,TextureFormat.R8,false,true)
                { name="Map relief", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear };
            tex.SetPixelData(BakeDepth(),0);
            tex.Apply(false,true);
            return tex;
        }

        internal Mesh Finish()
        {
            Mesh mesh = new() { name = "Model railway", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            int[] indices = new int[vertices.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            mesh.SetTriangles(indices, 0);
            vertices.Clear();
            colors.Clear();
            return mesh;
        }

        void Face(Vector3 a, Vector3 b, Vector3 c, int tint, float light = 1)
        {
            if (!palette.TryGetValue(tint, out Color color))
            {
                color = new Color((tint >> 16) / 255f, (tint >> 8 & 255) / 255f, (tint & 255) / 255f);
                if (QualitySettings.activeColorSpace == ColorSpace.Linear) color = color.linear;
                palette.Add(tint, color);
            }
            Vector3 n = Vector3.Cross(b-a, c-a).normalized;
            float sun = Mathf.Clamp01(Vector3.Dot(n, Sun));
            Color32 shaded = color * Color.Lerp(new Color(.40f,.43f,.65f), new Color(1.19f,1.15f,1.04f), sun) * light;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            colors.Add(shaded); colors.Add(shaded); colors.Add(shaded);
        }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int color)
        {
            Face(a,b,c,color);
            Face(a,c,d,color);
        }
        void Block(Vector3 p, float w, float h, float depth, int color, float yaw = 0)
        {
            float t = yaw * Mathf.Deg2Rad;
            Vector3 x = Point(Mathf.Cos(t), Mathf.Sin(t)) * (w*.5f), z = Vector3.Cross(x.normalized, Up) * (depth*.5f);
            Vector3 a = p-x-z, b = p-x+z, c = p+x+z, d = p+x-z, u = Up*h;
            Quad(a+u,b+u,c+u,d+u,color);
            Quad(a,b,b+u,a+u,color); Quad(b,c,c+u,b+u,color);
            Quad(c,d,d+u,c+u,color); Quad(d,a,a+u,d+u,color);
            Quad(d,c,b,a,color);
        }
        void Bar(Vector3 a, Vector3 b, float w, float h, int color)
        {
            var v = b-a;
            Block((a+b)*.5f,v.magnitude,h,w,color,Mathf.Atan2(v.z,v.x)*Mathf.Rad2Deg);
        }
        // Continuous edges follow the bends without overlapping coplanar box tops.
        void Strip(Vector3 a, Vector3 b, Vector3 l, Vector3 r, float width, float height, float rise, int color)
        {
            var u = Up*rise;
            var p = a-l*width+Up*height; var q = a+l*width+Up*height;
            var s = b-r*width+Up*height; var t = b+r*width+Up*height;
            Quad(p+u,q+u,t+u,s+u,color);
            Quad(p,p+u,s+u,s,color);
            Quad(t,t+u,q+u,q,color);
        }
        void Ring(Vector3 p, float radius, float top, float height, int color, int sides = 7, float depth = 1)
        {
            Vector3 q = p+Up*height;
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = Axis(i), b = Axis(i+1);
                Vector3 low = p+a*radius, high = q+a*top;
                Face(low,high,p+b*radius,color);
                if (top > 0) { Face(high,q+b*top,p+b*radius,color); Face(q,q+b*top,high,color); }
            }
            Vector3 Axis(int i)
            {
                float angle = 2*Mathf.PI*(i%sides)/sides;
                return Point(Mathf.Cos(angle),depth*Mathf.Sin(angle));
            }
        }

        const float Sea = -28;
        static float Channel(float z) => 82 + 69*Mathf.Sin(.009f*z+.3f) + 10*Mathf.Sin(.034f*z);
        static float River(float x,float z) => Mathf.Abs(x-Channel(z)) - (39 + 15*Mathf.Sin(.012f*z));
        static float Coast(float x,float z)
        {
            float u=Mathf.Abs(x), v=Mathf.Abs(z);
            float shore=Mathf.Min(Mathf.Min(504-u,355-v),.69f*(775-u-v));
            return shore+12*Mathf.Cos(z*.041f)+9*Mathf.Sin(.044f*x)+16*Mathf.Sin(.024f*(x+z));
        }
        static int Biome(float x, float z)
        {
            float edge = z + 29*Mathf.Cos(x*.016f);
            if (x < -123 && edge > -55) return Sand;
            if (edge > 36 && x > 155) return 0xC7D0F0;
            if (edge > -99 && x < 166) return Moss;
            if (x > 267) return 0x9A8548;
            return Meadow;
        }

        // A shared height field cuts the rock down to the sea on both sides of the gorge.
        // Near a cutting we blend the ground to the actual rail elevation instead of burying the train.
        readonly List<Vector3> alignment = new();
        float Ground(float x,float z,out float distance)
        {
            float nearest=float.MaxValue, rail=0;
            foreach (var p in alignment)
            {
                float dx=p.x-x, dz=p.z-z, d=dx*dx+dz*dz;
                if (d<nearest) { nearest=d; rail=p.y; }
            }
            distance=Mathf.Sqrt(nearest);
            float east=Mathf.SmoothStep(0,1,(x+50)/430);
            float north=Mathf.SmoothStep(0,1,(z+280)/475);
            float h=7 + east*59 + north*(77+east*14) +
                10*Mathf.Sin(.026f*x+.014f*z)+8*Mathf.Cos(.039f*z-.017f*x);
            h=Mathf.Lerp(rail-2,h,Mathf.SmoothStep(0,1,(distance-22)/65));
            for (int i=0;i<StationsCount;i++)
            {
                var p=Stop(i);
                float r=(x-p.x)*(x-p.x)+(z-p.z)*(z-p.z);
                if (r<94*94) h=Mathf.Lerp(p.y-2,h,Mathf.SmoothStep(0,1,(r-66*66)/4400f));
            }
            float coast=Mathf.Max(Coast(x,z), 39-distance);
            float gap=Mathf.Min(coast,River(x,z));
            // The western line traverses a second, dry ravine.
            float cut=Mathf.Abs(x+284+20*Mathf.Sin(.025f*z)) - 20;
            if (x < -160 && z > 0) h=Mathf.Lerp(14,h,Mathf.SmoothStep(0,1,Mathf.Max(cut,90-z)/31));
            return Mathf.Lerp(Sea-14,h,Mathf.SmoothStep(0,1,(gap+14)/39));
        }
        const int StationsCount = 8;
        Vector3 Land(float x,float z) => new(x,Ground(x,z,out _),z);

        void TerrainFace(Vector3 a,Vector3 b,Vector3 c)
        {
            Vector3 p=(a+b+c)/3;
            if (a.y<Sea && b.y<Sea && c.y<Sea) return;
            if (a.y<Sea || b.y<Sea || c.y<Sea)
            {
                // Skirt the shore with shallow water and a thin line of foam.
                var n = Vector3.Cross(b-a,c-a);
                var outwards = Point(n.x,n.z).normalized;
                Vector3 p0=default, p1=default;
                int hits=0;
                void CrossSea(Vector3 from,Vector3 to)
                {
                    if ((from.y<Sea)==(to.y<Sea)) return;
                    var edge = Vector3.Lerp(from,to,(Sea-from.y)/(to.y-from.y));
                    if (hits++==0) p0=edge; else p1=edge;
                }
                CrossSea(a,b); CrossSea(b,c); CrossSea(c,a);
                if (hits==2)
                {
                    if (Vector3.Cross(p1-p0,outwards).y<0) (p0,p1)=(p1,p0);
                    var deep=outwards*8+Up*.04f;
                    Quad(p0+Up*.08f,p1+Up*.08f,p1+deep,p0+deep,0x6B8CB6);
                    var foam=outwards*2+Up*.19f;
                    Quad(p0+Up*.25f,p1+Up*.25f,p1+foam,p0+foam,0xADD7ED);
                }
            }
            int biome=Biome(p.x,p.z);
            float grade=Vector3.Cross(b-a,c-a).normalized.y;
            int rock=biome==Sand ? (p.y>62 ? 0xC56554 : 0x863A3C) :
                p.x>140 ? (p.y>66?0x747FB3:0x5D6EAC) : (p.y>30?0x906959:0x6A4C4B);
            int tint=grade<.76f ? rock : p.y<Sea+10 ? 0xEFBF86 : biome;
            Face(a,b,c,tint,random.Next(96,105)*.01f);
        }

        void Island(ModelRailway.Track track)
        {
            for (float s=0;s<track.Length;s+=8) alignment.Add(track.At(s));
            // Recessed water tray in a walnut frame.
            Block(Up*-81,1152,28,1190,Beam);
            for (int i=-7;i<=7;i++) Block(new Vector3(0,-52,i*84),1152,12,82,i%2==0?0xA56945:Wood);
            Block(new Vector3(0,Sea-11,78),1118,8,1008,0xD9C08C);
            Block(new Vector3(0,Sea-4,78),1110,4,992,0x4A7B9A);
            for(int i=-1;i<=1;i+=2)
            for(int j=-1;j<=1;j+=2)
            {
                var pin = new Vector3(i*567,-40,78+j*505);
                Ring(pin,6,6,3,0xD9C08C,8);
                Block(pin+Up*3.1f,8,1,1,Wood,30);
            }
            const int nx=80,nz=58;
            var grid=new Vector3[nx+1,nz+1];
            for (int i=0;i<=nx;i++)
            for (int j=0;j<=nz;j++)
            {
                float x=(i-nx/2)*14 + random.Next(-4,5), z=(j-nz/2)*14 + random.Next(-4,5);
                grid[i,j]=Land(x,z);
                if (i==0 || j==0) continue;
                var a=grid[i-1,j-1]; var b=grid[i-1,j]; var c=grid[i,j]; var d=grid[i,j-1];
                TerrainFace(a,b,c);
                TerrainFace(a,c,d);
            }
            for (int i=0;i<385;i++)
            {
                int z=random.Next(-407,551);
                float x=i<110 ? Channel(z)+random.Next(-25,26) : random.Next(-539,540);
                if (Mathf.Min(Coast(x,z),River(x,z)) > -8) continue;
                Block(new Vector3(x,Sea+.37f,z),random.Next(4,23),.22f,random.Next(1,3),i%4==0?0xADD7ED:0x83C2EB);
            }
        }

        void Timber(Vector3 a,Vector3 b,float width,int color)
        {
            Vector3 axis=(b-a).normalized;
            Vector3 side=Vector3.Cross(axis,Up).normalized*(width*.5f);
            Vector3 v=Vector3.Cross(side,axis);
            Quad(a-side+v,a+side+v,b+side+v,b-side+v,color);
            Quad(b-side-v,b+side-v,a+side-v,a-side-v,color);
            Quad(a-side-v,a-side+v,b-side+v,b-side-v,color);
            Quad(b+side-v,b+side+v,a+side+v,a+side-v,color);
        }
        static bool Bridge(Vector3 p) => River(p.x,p.z)<34 ||
            (p.z>105 && Mathf.Abs(p.x+284+20*Mathf.Sin(.025f*p.z))<55);
        void Railway(ModelRailway.Track track)
        {
            for (float s=0;s<track.Length;s+=10)
            {
                float end=Mathf.Min(s+10,track.Length);
                var a=track.At(s); var b=track.At(end);
                var l=Vector3.Cross(track.Direction(s),Up).normalized;
                var r=Vector3.Cross(track.Direction(end),Up).normalized;
                if (Bridge((a+b)*.5f))
                {
                    bool trestle=a.z>0;
                    int girder=trestle ? Red : 0x425373;
                    Strip(a,b,l,r,16,-7,8,0x6B5C67);
                    for (int i=-1;i<=1;i+=2)
                    {
                        var left=a+l*14*i; var right=b+r*14*i;
                        Strip(left,right,l,r,2,-9,11,girder);
                        Strip(left,right,l,r,1.3f,7,2,0xF6BC33);
                        Block(left+Up,2,7,2,girder);
                        if ((int)s%40==0)
                        {
                            var next=track.At(s+40)+Vector3.Cross(track.Direction(s+40),Up).normalized*14*i;
                            Timber(left-Up*9,next-Up*34,4,girder);
                            Timber(next-Up*9,left-Up*34,4,girder);
                        }
                    }
                    if ((int)s%40==0)
                    {
                        float depth=a.y-Sea+4;
                        Block(a-Up*depth,12,depth-8,20,0x6E6172);
                        Block(a-Up*14,19,7,32,0xDEC6C4);
                        Block(a-Up*depth,16,6,23,0x89798C);
                        Block(a-Up*36,16,5,28,0xB1979B);
                    }
                }
                else Strip(a,b,l,r,14,-14,15,0xB1979B);
                Bar(a-l*12+Up*1.25f,a+l*12+Up*1.25f,4.8f,2,Beam);
                for (int i=-1;i<=1;i+=2)
                {
                    var p=a+l*7*i; var q=b+r*7*i;
                    Strip(p,q,l,r,1.6f,3.3f,2,Slate);
                    Strip(p,q,l,r,1,5.4f,.6f,0xDEC6C4);
                }
            }
        }

        internal void Landscape(ModelRailway.Track track)
        {
            Island(track);
            Railway(track);

            // Broken skyline behind the pass. Overlapping ridges have different snow lines.
            Peak(198,248,81,216); Peak(275,245,101,255); Peak(370,244,96,226);
            Peak(447,205,69,183); Peak(281,36,53,177);
            Mesa(-432,232,69,78); Mesa(-362,283,50,59); Mesa(-175,288,53,64);
            Mesa(-329,53,52,53); Mesa(-192,34,41,38);
            Mine();
            Village();
            Forest();
            Falls();
            MeadowFlowers();
            for (int i=0;i<StationsCount;i++)
            {
                Vector3 p=Stop(i);
                Vector3 along=track.Direction(track.Station(i));
                along.y=0;
                along=along.normalized;
                if (along.x < 0) along = -along;
                Vector3 across=Vector3.Cross(along,Up);
                p += across * (i == 5 ? 20 : i == 7 ? 13 : 0);
                int first = vertices.Count;
                Block(Point(0,37)-Up*21,95,25,24,0x89798C);
                Block(Point(0,37)+Up*4.1f,97,2,26,0xDEC6C4);
                Block(Point(0,27)+Up*6.2f,92,1,3,Gold);
                House(new Vector3(-12,6,43),36,i==4?Snow:i>=6?0x814C32:Red);
                Block(Point(30,34)+Up*6.3f,3,30,3,Slate);
                Block(Point(30,34)+Up*35,9,10,7,Slate);
                Block(Point(30,30)+Up*37,5,6,2,Gold);
                Block(Point(17,36)+Up*6.3f,10,6,8,Wood);
                for (int k=first;k<vertices.Count;k++)
                {
                    Vector3 v=vertices[k];
                    vertices[k]=p+along*v.x+Up*v.y+across*v.z;
                }
            }
        }

        void Peak(float x,float z,float r,float summit)
        {
            var tip=new Vector3(x,summit,z);
            const int count=10;
            var baseRing=new Vector3[count];
            var shoulder=new Vector3[count];
            var cap=new Vector3[count];
            for(int i=0;i<count;i++)
            {
                float a=i*Mathf.PI*2/count;
                var dir=Point(Mathf.Cos(a),Mathf.Sin(a)*.71f);
                var b=dir*(r*random.Next(84,116)*.01f);
                baseRing[i]=Point(x,z)+b+Up*54;
                shoulder[i]=tip+b*.60f-Up*random.Next(72,96);
                cap[i]=tip+b*(i%2==0?.41f:.24f)-Up*(i%2==0?58:32);
            }
            for(int i=0;i<count;i++)
            {
                int j=(i+1)%count;
                Quad(baseRing[i],shoulder[i],shoulder[j],baseRing[j],0x6475B3);
                Quad(shoulder[i],cap[i],cap[j],shoulder[j],Rock);
                Face(cap[i],tip,cap[j],i%3==0?0xDFDDEE:Snow);
            }
        }
        void Mesa(float x,float z,float r,float h)
        {
            Vector3 p=Land(x,z);
            Ring(p-Up*55,r*1.14f,r*.82f,55+h*.32f,0x863A3C);
            Ring(p+Up*(h*.32f),r*.82f,r*.74f,h*.18f,0xE77B4C);
            Ring(p+Up*(h*.5f),r*.74f,r*.68f,h*.35f,Rust);
            Ring(p+Up*(h*.85f),r*.74f,r*.65f,h*.15f,0xF7935E);
        }
        void Mine()
        {
            Vector3 p=Land(-435,177);
            Block(p-Up*12,56,52,22,Beam);
            Block(p+Point(0,-12),32,33,5,0x1D1C2D);
            Block(p+Point(0,-14)+Up*34,59,7,9,0xDB945C);
            for (int i=-1;i<=1;i+=2) Block(p+Point(i*21,-14)-Up*9,6,48,7,0xDB945C);
            for (int j=0;j<6;j++) Ring(Land(-460+j*10,147)-Up*4,7,3,random.Next(9,17),Gold,5);
            // Old headframe and hoist wheel.
            Vector3 foot=Land(-394,149);
            for(int k=-1;k<=1;k+=2)
            {
                Timber(foot+Point(k*18,0)-Up*11,foot+Point(k*10,0)+Up*69,6,Beam);
                Timber(foot+Point(k*16,0),foot+Point(-k*13,0)+Up*44,4,Wood);
            }
            Block(foot+Up*48,37,5,19,0xDB945C);
            Block(foot+Up*68,35,6,17,Red);
            Wheel(foot+new Vector3(0,58,-10),10,Gold);
        }
        void Village()
        {
            for(int i=0;i<9;i++)
            {
                float x=-404+i*12;
                for(int j=0;j<8;j++)
                {
                    Vector3 a=Land(x+j*1.8f,-162+11*j), b=Land(x+(j+1)*1.8f,-151+11*j);
                    Timber(a,b,10,i%2==0?Gold:0xDA993A);
                }
            }
            Vector3 mill=Point(-283,-146);
            Ring(mill-Up*8,24,14,74,Cream);
            Ring(mill+Up*66,24,0,27,Red);
            Block(mill+Point(0,-21)+Up*18,10,19,5,Wood);
            House(Land(-453,-167),32,Red); House(Land(-436,-112),28,0x425373);
            House(Land(-98,-306),31,Red); House(Land(-62,-280),22,0xCE6758);
            for(int j=0;j<9;j++)
            {
                Vector3 p=Land(-247+j*21,-92+9*Mathf.Sin(j));
                Block(p-Up*5,4,19,4,Wood);
                if (j>0) Timber(p+Up*9,Land(-268+j*21,-92+9*Mathf.Sin(j-1))+Up*9,3,0xDB945C);
            }
            for(int i=0;i<5;i++)
            {
                Vector3 p=Land(-212+i*29,-135+i%2*20);
                Ring(p+Up*2,8,6,9,Cream,7,.8f);
                Block(p+new Vector3(6,4,-3),6,7,6,Slate);
            }
        }
        void Falls()
        {
            // Water falls down the west lip of the gorge, below the high trestle.
            Vector3 lip=default,crest=default,mid=default,bottom=default;
            for(int i=0;i<=8;i++)
            {
                float z=-55+i*4;
                float x=Channel(z)-(39+15*Mathf.Sin(.012f*z));
                var a=Land(x-27,z)+Up*2;
                var d=new Vector3(x+13,Sea+1,z-8);
                var b=a+new Vector3(12,-2,-1);
                var c=Vector3.Lerp(b,d,.46f)+Point(6,-1);
                int color=i%3==0?0xADD7ED:0x83C2EB;
                if(i>0)
                {
                    Quad(lip,a,b,crest,color);
                    Quad(crest,b,c,mid,color);
                    Quad(mid,c,d,bottom,color);
                }
                lip=a; crest=b; mid=c; bottom=d;
                Ring(bottom,random.Next(6,11),4,random.Next(3,8),0xE7E1EA);
            }
        }
        void MeadowFlowers()
        {
            var rng=new System.Random(733);
            for(int i=0;i<210;i++)
            {
                float x=rng.Next(-453,464),z=rng.Next(-325,155);
                float y=Ground(x,z,out float distance);
                if(distance<29 || River(x,z)<32 || Coast(x,z)<29 || y<0 ||
                    (x<-261 && z<-65) || Biome(x,z)==0xC7D0F0) continue;
                int color=Biome(x,z)==Sand?0xD14959:(i%4==0?Cream:0xADBC4A);
                for(int j=0;j<3;j++)
                {
                    var p = new Vector3(x+4*j,y-2,z+rng.Next(-5,6));
                    Face(p,p+new Vector3(2,8,2),p+Point(4,0),color);
                }
            }
        }
        void Forest()
        {
            var planted = new List<Vector3>();
            for (int n=0;n<1160;n++)
            {
                float x=random.Next(-491,492),z=random.Next(-322,323);
                float y=Ground(x,z,out float separation);
                if (separation<38 || River(x,z)<25 || Coast(x,z)<22 || (x<-241 && z<-64) ||
                    (x>168 && z>177) || (x<-300 && z>102) || (x<-126 && z>260) ||
                    (x<-137 && x>-395 && z>-2 && z<115) || (x>-242 && x<-39 && z<-60) ||
                    (x<315 && x>224 && z>0 && z<78)) continue;
                int biome=Biome(x,z);
                if (biome!=Moss && n>545) continue;
                Vector3 p=new(x,y,z);
                bool clear=true;
                for(int i=0;i<StationsCount;i++) if ((Stop(i)-p).sqrMagnitude<77*77) clear=false;
                foreach(var other in planted) if ((other-p).sqrMagnitude<23*23) clear=false;
                if (!clear) continue;
                planted.Add(p);
                if (biome==Sand) Cactus(p-Up*3);
                else if (n%7==0) Ring(p-Up*5,13,6,14,biome==Moss?0x6B7F38:0x948393,6);
                else Tree(p,random.Next(9,18),biome==Moss && n%3!=0,biome==0xC7D0F0);
            }
        }

        void House(Vector3 p,float w,int roof)
        {
            Block(p-Up*9,w,34,24,Cream);
            Block(p+Point(0,-12),9,18,3,Beam);
            for (int i=-1;i<=1;i+=2)
            {
                Block(p+Point(w*.32f*i,-12)+Up*9,7,10,2,Slate);
                Block(p+Point(w*.32f*i,-13)+Up*11,4,6,1,0xFEECA1);
            }
            var a=p+new Vector3(-w/2-4,24,-17);
            var ridge=p+new Vector3(-w/2-4,39,0);
            var b=p+new Vector3(-w/2-4,24,17);
            var d=Vector3.right*(w+8);
            Quad(a,ridge,ridge+d,a+d,roof);
            Quad(ridge,b,b+d,ridge+d,roof);
            Face(a,b,ridge,Beam); Face(a+d,ridge+d,b+d,Beam);
            Block(p+new Vector3(-w*.26f,32,4),6,14,6,Beam);
            Block(p+new Vector3(-w*.26f,45,4),8,3,8,0xB1979B);
        }
        void Wheel(Vector3 p,float r,int tint)
        {
            for (int i=0;i<10;i++)
            {
                float a=i*Mathf.PI*.2f, b=(i+1)*Mathf.PI*.2f;
                Vector3 u=new(Mathf.Cos(a),Mathf.Sin(a),0), v=new(Mathf.Cos(b),Mathf.Sin(b),0);
                Face(p,p+v*r,p+u*r,0x252C3F);
                Face(p-Vector3.forward,p-Vector3.forward+v*r*.52f,p-Vector3.forward+u*r*.52f,tint);
            }
        }
        void Tree(Vector3 p, float r, bool leafy, bool snow)
        {
            Block(p-Up*9,5,r*1.6f+9,5,Beam);
            if (leafy)
            {
                Ring(p+Up*r,r*.68f,r,r*.79f,Pine);
                Ring(p+Up*(r*1.79f),r,r*.43f,r,random.Next(2)==0?0x566D3A:0x7A9B3C);
            }
            else
            {
                Ring(p+Up*(r*.54f),r,0,r*2,Pine);
                Ring(p+Up*(r*1.49f),r*.77f,0,r*1.8f,snow ? Snow : 0x466162);
            }
        }
        void Cactus(Vector3 p)
        {
            Ring(p,5,4,33,Pine,6);
            Block(p+Up*12,23,6,5,Pine);
            for (int i=-1;i<=1;i+=2) Ring(p+Point(i*10,0)+Up*13,3,3,11+4*i,0x566D3A,5);
            Ring(p+Up*33,4,1,4,0xF2617B,5);
        }

        internal void Vehicle(bool loco)
        {
            int paint = loco ? Red : 0x2F5A71;
            Block(Up*8,51,6,23,Slate);
            Block(Up*14,49,12,22,paint);
            Block(Up*19,50,3,23,Gold);
            Block(Up*24+Point(loco ? -12 : 0,0),loco?22:47,10,22,paint);
            Block(Up*32+Point(loco ? -12 : 0,0),loco?24:49,2,24,0xF9DA7C);
            Block(Up*34+Point(loco ? -12 : 0,0),loco?27:51,4,26,Slate);
            for (int i=-1; i<=1; i+=2)
            {
                for (int j=-1; j<=1; j++)
                {
                    Wheel(new Vector3(15*j,12,12*i),6,Gold);
                    if (!loco || j<0) Block(new Vector3(13*j,25,11*i),9,7,2,Glass);
                }
            }
            if (!loco) return;
            Ring(new Vector3(4,26,0),4,3,6,Gold);
            Block(new Vector3(-11,38,0),15,2,16,Red);
            Block(new Vector3(0,27,0),2,5,15,0xFEECA1);
            Ring(new Vector3(16,26,0),4,6,10,Slate);
            Ring(new Vector3(16,36,0),7,7,3,0x252C3F);
            Block(new Vector3(25,18,0),4,6,9,0xFFF8DA);
            Block(new Vector3(25,9,0),4,4,26,Red);
        }
        internal void Puff()
        {
            Ring(Up*-.66f,.5f,1,.66f,0xC7D0F0);
            Ring(Vector3.zero,1,.5f,.77f,Snow);
        }
        internal void Sails()
        {
            for (int i=0; i<4; i++)
            {
                float a=i*Mathf.PI/2;
                Vector3 v=new(Mathf.Cos(a),Mathf.Sin(a),0), u=new(-v.y,v.x,0);
                Quad(v*5, v*38, v*38+u*9, v*7+u*4, Cream);
                Quad(v*4-u*2,v*39-u*2,v*39,v*4,Wood);
            }
            Block(new Vector3(0,-5,0),10,10,8,Gold);
        }
    }
}
