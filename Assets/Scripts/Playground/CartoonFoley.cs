using System;

namespace ConductorChaos
{
    // One-shot Foley at 32 kHz. All pitches in Hz, all envelopes in seconds.
    internal static class CartoonFoley
    {
        internal enum Cue { Toot, Arrive, Rails, Pop, Locked, Brake, Slide, Latch, Bump, Wrong, Warning, Won, Failed, Select, Points, Wrench, Net, Ignite, Spray }
        internal const int Rate = 32000;
        // A seamless low rumble for machines without the optional recorded carriage loop.
        internal static float[] Rolling()
        {
            var rng = new Random(2401);
            var pcm = new float[Rate*5];
            double bass=0, mid=0, high=0;
            for (int i=0;i<pcm.Length;i++)
            {
                double n=rng.NextDouble()*2-1;
                bass+=.008*(n-bass);
                mid+=.057*(n-mid);
                high+=.35*(n-high);
                pcm[i]=(float)(.72*Math.Tanh((mid-bass)*1.45+bass*.66+(high-mid)*.11));
            }
            for(int i=0;i<Rate;i++)
            {
                double f=i*Math.PI/(2*Rate);
                pcm[i]=(float)(pcm[i]*Math.Sin(f)+pcm[4*Rate+i]*Math.Cos(f));
            }
            Array.Resize(ref pcm,4*Rate);
            return pcm;
        }

        internal static float[] Render(Cue cue)
        {
            var random = new Random(282 + (int)cue);
            float[] mix = new float[Rate * 2];
            int length = 0;
            // Phase accumulation avoids clicks when a reed bends or a spring oscillates.
            void Tone(double at, double seconds, double from, double to, double gain, double attack = .003,
                double decay = 3, double wobble = 0, double harmonics = .08)
            {
                double phase = 0;
                int offset = (int)(at*Rate), n = (int)(seconds*Rate);
                for (int i=0; i<n; i++)
                {
                    double t = (double)i/Rate, u = (double)i/n;
                    double f = to + (from-to)*Math.Exp(-6*u) + wobble*Math.Sin(t*43)*Math.Exp(-2*u);
                    phase += 2*Math.PI*f/Rate;
                    double envelope = Math.Min(1,t/attack)*Math.Min(1,(seconds-t)/.021)*Math.Exp(-decay*u);
                    mix[offset+i] += (float)(gain*envelope*(Math.Sin(phase)+harmonics*(Math.Sin(2*phase)+.42*Math.Sin(3*phase))));
                }
                length = Math.Max(length, offset+n);
            }
            void Air(double at, double seconds, double gain, double low, double high, double decay=4)
            {
                double a=0, b=0;
                int offset=(int)(at*Rate), n=(int)(seconds*Rate);
                for (int i=0; i<n; i++)
                {
                    double x=random.NextDouble()*2-1;
                    a += (x-a)*high;
                    b += (x-b)*low;
                    double env = Math.Min(1,i/55.0)*Math.Min(1,(n-i)/450.0)*Math.Exp(-decay*i/n);
                    mix[offset+i] += (float)((a-b)*gain*env);
                }
                length = Math.Max(length, offset+n);
            }
            void Chime(double at, double note)
            {
                Tone(at,.61,note*1.013,note,.52,.002,4);
                Tone(at,.36,note*2.013,note*2.013,.16,.001,5);
                Tone(at,.18,note*3.47,note*3.47,.085,.001,6);
                Air(at,.039,.14,.12,.89);
            }
            void Whistle(double at, double note, double duration)
            {
                // Air pressure drives three slightly detuned pipes with staggered attacks.
                Air(at,duration+.18,.48,.035,.28,2.1);
                for (int pipe=0;pipe<3;pipe++)
                {
                    double phase=0, drift=0, air=0;
                    double pitch=note*(pipe==0?1:pipe==1?1.194:1.506);
                    int start=(int)((at+.009*pipe)*Rate);
                    int n=(int)(duration*Rate);
                    for (int k=0;k<n;k++)
                    {
                        double t=(double)k/Rate;
                        double hiss=random.NextDouble()*2-1;
                        drift+=.004*(hiss-drift);
                        air+=.18*(hiss-air);
                        double open=1-Math.Exp(-t*48);
                        double close=Math.Min(1,(duration-t)/.125);
                        double pressure=open*close;
                        phase+=2*Math.PI*pitch/Rate*(.948+.052*pressure+drift*.091);
                        double bore=Math.Sin(phase)+.29*Math.Sin(phase*2)+.18*Math.Sin(phase*3)+.085*Math.Sin(phase*5);
                        mix[start+k]+=(float)((bore*(1+.33*air)+.17*air)*pressure*(.285-pipe*.052));
                    }
                    length=Math.Max(length,start+n);
                }
            }
            // An impulse excites stationary resonances. Their decay and spacing distinguish
            // wood, sprung fittings and steel without a shared downward pitch sweep.
            void Ring(double at, double hz, double seconds, double level) =>
                Tone(at, seconds, hz, hz, level, .0006, 5, 0, 0);

            void Key(double at, double scale, double level)
            {
                Air(at, .022, level * .75, .19, .94, 5);
                Ring(at, 714 * scale, .056, level * .34);
                Ring(at, 1832 * scale, .047, level * .26);
                Ring(at, 3150 * scale, .031, level * .12);
            }

            void Steel(double at, double scale, double level)
            {
                Air(at, .042, level * .72, .12, .92, 6);
                Ring(at, 438 * scale, .18, level * .32);
                Ring(at, 1093 * scale, .42, level * .24);
                Ring(at, 1795 * scale, .26, level * .12);
                Ring(at, 2902 * scale, .16, level * .09);
            }

            switch (cue)
            {
                case Cue.Toot:
                    Whistle(0, 349, .24);
                    Whistle(.303, 351, .43);
                    break;
                case Cue.Arrive:
                    // Single brass bell with a slowly beating pair of partials.
                    Ring(0, 698, 1.15, .29);
                    Ring(0, 702, 1.07, .16);
                    Ring(0, 1057, .74, .19);
                    Ring(0, 1644, .94, .12);
                    Ring(0, 2815, .31, .07);
                    Air(0, .025, .21, .12, .87);
                    break;
                case Cue.Rails:
                    Steel(0, .69, .58);
                    Steel(.096, .74, .38);
                    Ring(0, 168, .13, .22);
                    Ring(.096, 174, .11, .13);
                    break;
                case Cue.Pop: // Fingers closing around a handle, fabric first.
                    Air(0, .125, .53, .048, .43, 2.8);
                    Key(.034, .72, .48);
                    Air(.047, .092, .29, .16, .69);
                    break;
                case Cue.Locked:
                    Key(0, .62, .8);
                    Key(.066, .78, .43);
                    Ring(.07, 294, .19, .17);
                    break;
                case Cue.Brake:
                    Air(0, .86, .64, .022, .31, 2.2);
                    Air(.048, .62, .23, .2, .79, 2.4);
                    Tone(.027, .52, 1260, 1075, .063, .095, 1.7, 23);
                    Tone(.08, .39, 853, 784, .043, .075, 2, 15);
                    break;
                case Cue.Slide:
                    Air(0, .44, .7, .014, .3, 1.6);
                    for (int k = 0; k < 8; k++)
                        Ring(.012 + k * .044, 275 + random.Next(38), .09, .088);
                    Key(.37, .7, .42);
                    break;
                case Cue.Latch:
                    Key(0, .82, .81);
                    Ring(.005, 284, .108, .27);
                    Steel(.056, .93, .57);
                    break;
                case Cue.Bump:
                    // Soft coat brushing the floor, followed by the rattle of a brass button.
                    Air(0, .15, .9, .019, .19, 3.8);
                    Air(.012, .126, .4, .08, .5, 3.2);
                    Ring(0, 191, .078, .14);
                    Key(.063, 1.36, .27);
                    Key(.104, 1.29, .13);
                    break;
                case Cue.Wrong:
                    Ring(0, 392, .235, .31);
                    Ring(.115, 311, .39, .38);
                    Ring(.115, 933, .18, .091);
                    break;
                case Cue.Warning:
                    Chime(0, 587);
                    Chime(.17, 784);
                    break;
                case Cue.Won:
                    Chime(0, 523); Chime(.115, 659); Chime(.23, 784); Chime(.42, 1047);
                    break;
                case Cue.Failed:
                    Chime(0, 523); Chime(.19, 415); Chime(.43, 311);
                    Ring(.43, 156, .8, .16);
                    break;
                case Cue.Select:
                    Ring(0, 784, .135, .3);
                    Ring(.042, 1175, .194, .19);
                    break;
                case Cue.Points:
                    Key(0, .61, .7);
                    Air(.015, .18, .61, .04, .45, 1.7);
                    Steel(.14, .54, .9);
                    Ring(.146, 196, .172, .25);
                    Steel(.184, .65, .34);
                    break;
                case Cue.Wrench:
                    Steel(0, 1.27, .86);
                    Steel(.055, 1.52, .22);
                    break;
                case Cue.Net:
                    Air(0, .22, .58, .08, .56, 2.2);
                    for (int k = 0; k < 5; k++)
                        Air(.03 + k * .021, .04, .38, .11, .72);
                    Ring(.125, 988, .34, .18);
                    Ring(.208, 1319, .44, .15);
                    break;
                case Cue.Ignite:
                    Air(0, .68, 1.05, .01, .144, 2);
                    for (int k = 0; k < 24; k++)
                        Air(random.NextDouble() * .83, .019 + random.NextDouble() * .045,
                            .09 + random.NextDouble() * .39, .08, .8, 6);
                    break;
                case Cue.Spray:
                    // Continuous turbulent air. Vary pressure slowly instead of repeating a blast.
                    double jet = 0, low = 0, mist = 0, pressure = 0;
                    for (int i = 0; i < mix.Length; i++)
                    {
                        double noise = random.NextDouble() * 2 - 1;
                        pressure += .0007 * (random.NextDouble() * 2 - 1 - pressure);
                        jet += .21 * (noise - jet);
                        low += .027 * (noise - low);
                        mist += .58 * (noise - mist);
                        double seam = Math.Min(1, Math.Min(i, mix.Length - 1 - i) / 90.0);
                        mix[i] = (float)(seam * Math.Tanh((jet - low + .31 * (mist - jet)) * (.65 + pressure * 3)));
                    }
                    return mix;
            }
            // Short early reflections give the strikes a wooden carriage around them.
            int tail=length;
            length+=Rate/6;
            for (int i=tail-1;i>=0;i--)
            {
                mix[i+521]+=mix[i]*.152f;
                mix[i+989]+=mix[i]*.097f;
                mix[i+1543]+=mix[i]*.076f;
                mix[i+3209]+=mix[i]*.043f;
                mix[i+5017]+=mix[i]*.025f;
            }
            Array.Resize(ref mix,length);
            for (int i=0; i<length; i++) mix[i]=(float)(.92*Math.Tanh(mix[i]*1.3));
            return mix;
        }
    }
}
