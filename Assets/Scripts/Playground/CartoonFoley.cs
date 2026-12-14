using System;

namespace ConductorChaos
{
    // One-shot Foley at 32 kHz. All pitches in Hz, all envelopes in seconds.
    internal static class CartoonFoley
    {
        internal enum Cue { Toot, Arrive, Rails, Pop, Locked, Brake, Slide, Latch, Bump, Wrong, Warning, Won, Failed }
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
            void Knock(double at, double scale)
            {
                // Short broadband strike followed by independent steel and sleeper resonances.
                Air(at,.052,scale*.86,.06,.91,6);
                Air(at+.005,.24,scale*1.72,.006,.13,4.2);
                Tone(at,.163,147,81,.36*scale,.0015,5);
                Tone(at+.004,.176,209,204,.19*scale,.001,4);
                Tone(at+.009,.135,416,414,.085*scale,.001,4);
                Tone(at,.25,983,980,.06*scale,.001,6);
                Tone(at+.002,.17,1741,1740,.045*scale,.001,7);
            }
            switch (cue)
            {
                case Cue.Toot: Whistle(0,356,.27); Whistle(.31,371,.47); break;
                case Cue.Arrive:
                    Knock(0,.35);
                    Tone(.018,.85,697,696,.24,.001,4);
                    Tone(.018,.63,1057,1057,.18,.001,5);
                    Tone(.018,.81,1644,1644,.13,.001,5);
                    Tone(.018,.32,2815,2814,.08,.001,6);
                    Air(.015,.028,.29,.12,.87);
                    break;
                case Cue.Rails: Knock(0,.95); Knock(.108,.71); Air(0,.31,.52,.002,.048,2); break;
                case Cue.Pop: Knock(0,.41); Tone(.01,.12,162,362,.18,.004,3); break;
                case Cue.Locked: Knock(0,.72); Tone(.055,.175,340,132,.48,.006,3,23,.32); break;
                case Cue.Brake:
                    Air(0,.83,.5,.012,.19,2);
                    Tone(.035,.48,1398,621,.044,.08,1.8,94,.22);
                    Tone(.06,.41,981,490,.056,.06,2,70);
                    Knock(.41,.28); break;
                case Cue.Slide:
                    Knock(0,.56); Air(.025,.39,.68,.018,.39,2);
                    Air(.035,.37,.74,.01,.155,1.7); break;
                case Cue.Latch: Knock(0,1); Knock(.048,.48); Tone(.02,.23,752,682,.18,.001,5); break;
                case Cue.Bump:
                    // A short dull body thud; the old falling, wobbling tone sounded like an animal.
                    Knock(0,1); Tone(.006,.19,150,72,.5,.002,6); break;
                case Cue.Wrong:
                    Tone(0,.16,347,304,.37,.012,1,4,.48);
                    Tone(.168,.39,298,143,.51,.018,1.6,19,.49); break;
                case Cue.Warning: Knock(0,.55); Chime(.05,588); break;
                case Cue.Won: Chime(0,523); Chime(.115,659); Chime(.23,784); Whistle(.37,525,.48); break;
                case Cue.Failed:
                    Tone(0,.32,328,281,.46,.03,1.2,9,.48);
                    Tone(.31,.77,271,89,.54,.025,1.45,28,.6); Knock(.99,.52); break;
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
