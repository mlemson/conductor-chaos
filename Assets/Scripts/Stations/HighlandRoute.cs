using UnityEngine;

namespace ConductorChaos.Stations
{
    // One closed main line. Each alternative shares its endpoints and endpoint tangents
    // with the main line. All distances in the table are metres, Y is rail height.
    internal static class HighlandRoute
    {
        internal const string Destination = "HighlandCircuit";
        internal const int FirstFork = 2, FirstMerge = 8, SecondFork = 18, SecondMerge = 24;
        internal static readonly Vector3 Offset = new(4200, 0, 0);
        static readonly Vector3[] Main = {
            new(-460,5,-760), new(-345,5,-760), new(-220,5,-760), // Haven
            new(-55,9,-807), new(97,22,-965), new(250,22,-965),
            new(395,22,-965), new(532,20,-861), new(650,16,-760),
            new(768,16,-659), new(857,22,-507), new(860,38,-323),
            new(770,55,-173), new(770,55,-30), new(770,55,99), // Woud
            new(889,72,257), new(873,112,536), new(698,112,568),
            new(525,116,600), new(353,137,658), new(208,151,783),
            new(64,151,783), new(-80,151,783), new(-238,135,699),
            new(-373,118,598), new(-519,104,550), new(-681,104,550), // Mijn
            new(-849,97,508), new(-967,73,314), new(-973,60,137),
            new(-860,42,-25), new(-845,29,-208), new(-950,15,-373),
            new(-913,7,-542), new(-775,5,-687), new(-608,5,-760)
        };
        static readonly Vector3[] Cut = {
            Main[2], new(-54,5,-715), new(129,6,-669), new(328,6,-654),
            new(498,14,-776), Main[8]
        };
        static readonly Vector3[] Lake = {
            Main[18], new(350,110,529), new(275,97,377), new(171,86,278),
            new(44,86,278), new(-83,86,278), new(-221,95,329), new(-230,118,531), Main[24]
        };

        internal const int Samples = 64;
        internal static readonly (int line, int knot, string name, string job)[] Stops = {
            (0,0,"Baaihaven","Breng de flamingo naar het gele vak"),
            (0,5,"Duinlicht","Schenk twee kopjes koffie vol"),
            (0,13,"Dennenbeek","Dweil de modder van het perron"),
            (0,17,"Arendskam","Vang de geit met het net"),
            (0,21,"Wolkenpas","Zet de vogelkooi in de trein"),
            (0,26,"Koperklif","Blus het vuur met je vrije hand"),
            (2,4,"Spiegelmeer","Breng surfplank en plant naar het gele vak")
        };

        internal static readonly Vector3[][] Lines = { Sample(Main,0,0), Sample(Cut,FirstFork,FirstMerge), Sample(Lake,SecondFork,SecondMerge) };

        static Vector3[] Sample(Vector3[] knots, int entry, int exit)
        {
            bool loop = knots == Main;
            int count = loop ? knots.Length : knots.Length-1;
            var path = new Vector3[count*Samples+1];
            for (int i=0; i<count; i++)
            {
                Vector3 a = knots[i], b = knots[(i+1)%knots.Length];
                Vector3 start = i == 0 ? Tangent(entry) : (b-knots[i-1])*.5f;
                Vector3 end = i+1 == count ? Tangent(exit) : (knots[(i+2)%knots.Length]-a)*.5f;
                for (int j=0; j<Samples; j++)
                {
                    float t = (float)j/Samples;
                    float u = 1-t;
                    path[i*Samples+j] = a*(u*u*(1+2*t)) + b*(t*t*(1+2*u)) + (start*u-end*t)*(t*u);
                }
            }
            path[^1] = loop ? knots[0] : knots[^1];
            // Keep each pair of rails at the same grade while the turnout fans out.
            void MatchGrade(int index, int junction, int step)
            {
                var axis = Tangent(junction);
                var slope = axis.y/(axis.x*axis.x+axis.z*axis.z);
                for (int j=1; j<Samples; j++)
                {
                    ref Vector3 p = ref path[index+j*step];
                    Vector3 delta = p-Main[junction];
                    float grade = Main[junction].y + (delta.x*axis.x+delta.z*axis.z)*slope;
                    p.y = Mathf.Lerp(grade,p.y,Mathf.SmoothStep(0,1,(j-12)/46f));
                }
            }
            if (loop)
            {
                MatchGrade(FirstFork*Samples,FirstFork,1);
                MatchGrade(FirstMerge*Samples,FirstMerge,-1);
                MatchGrade(SecondFork*Samples,SecondFork,1);
                MatchGrade(SecondMerge*Samples,SecondMerge,-1);
            }
            else
            {
                MatchGrade(0,entry,1);
                MatchGrade(path.Length-1,exit,-1);
            }
            // Ease onto a level straight for the whole platform, including the loop seam.
            foreach (var stop in Stops)
            {
                if (knots != (stop.line == 0 ? Main : Lake)) continue;
                int centre = stop.knot*Samples;
                var origin = path[centre];
                Vector3 axis = knots[(stop.knot+1)%knots.Length]-knots[(stop.knot+knots.Length-1)%knots.Length];
                axis.y = 0;
                axis.Normalize();
                for (int j=-Samples; j<=Samples; j++)
                {
                    int index = (centre+j+count*Samples)%(count*Samples);
                    var d = path[index]-origin;
                    float along = Vector3.Dot(d,axis);
                    float blend = Mathf.SmoothStep(0,1,(Mathf.Abs(along)-32)/92);
                    path[index] = Vector3.Lerp(origin+axis*along,path[index],blend);
                }
            }
            return path;

            static Vector3 Tangent(int k) => (Main[(k+1)%Main.Length]-Main[(k+Main.Length-1)%Main.Length])*.5f;
        }

        internal static bool Bridge(int line, float k) => line switch
        {
            0 => k is > 3.2f and < 4.1f or > 14.45f and < 15.62f or > 27.1f and < 28.5f or > 32.2f and < 33.25f,
            1 => k is > 1.15f and < 3.95f,
            _ => k is > 1.72f and < 2.45f or > 5.55f and < 6.05f
        };
        internal static bool Tunnel(int line, float k) =>
            line == 0 && k is > 10.1f and < 11.35f or > 19.1f and < 19.88f or > 30.2f and < 31.32f;
    }
}
