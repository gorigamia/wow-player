using System;

// AutoEq FixedBandEQ, adapted from multiple measurements. See AutoEq-LICENSE.txt.
class Headphones {
    public readonly string Name;
    public readonly float Preamp;
    public readonly float[] Bands;
    Headphones(string name,float preamp,params float[] gains){Name=name;Preamp=preamp;Bands=gains;}
    public static readonly Headphones[] All={
        new Headphones("Sem correção",0,new float[10]),
        new Headphones("AKG K52",-8.0f, -6.3f, 0.9f, -8.3f, -3.6f, 1.3f, -0.7f, 8.1f, 1.1f, -3.0f, -4.4f),
        new Headphones("AKG K72",-8.0f, -3.2f, 2.1f, -6.5f, -4.5f, -3.3f, 2.4f, 7.7f, 0.5f, -3.2f, 2.4f),
        new Headphones("AKG K92",-7.6f, -5.7f, 3.8f, -8.0f, -4.7f, -4.3f, 2.5f, 7.2f, 1.2f, -1.4f, -0.6f),
        new Headphones("AKG K240 Studio",-7.1f, 6.0f, 5.9f, -0.5f, -3.6f, -1.2f, 0.1f, 1.4f, 3.4f, -1.5f, 2.7f),
        new Headphones("AKG K361",-4.4f, -3.5f, -1.1f, -3.0f, -0.8f, 0.8f, -0.5f, -1.5f, 4.7f, 0.4f, -2.8f),
        new Headphones("AKG K371",-4.8f, -3.0f, 1.2f, -1.4f, -1.8f, 0.8f, -0.8f, -0.3f, 3.0f, -0.2f, 4.8f),
        new Headphones("Sony MDR-7506",-7.7f, 3.8f, -0.9f, -0.2f, 2.1f, 0.5f, 1.7f, 0.3f, -3.0f, -3.0f, 7.9f),
        new Headphones("Sony WH-1000XM3",-4.4f, -4.8f, -2.6f, -7.1f, -1.1f, -2.4f, 2.3f, 3.3f, 3.8f, -0.4f, 2.4f),
        new Headphones("Sony WH-1000XM4",-5.8f, -4.3f, -1.8f, -5.8f, -1.4f, 0.5f, -0.6f, 6.0f, -0.8f, 1.0f, -2.2f),
        new Headphones("Sony WH-1000XM5",-9.0f, -3.7f, -1.6f, -5.2f, -3.3f, 1.3f, 1.8f, 5.3f, -2.4f, 1.3f, 9.0f),
        new Headphones("Audio-Technica ATH-M20x",-6.7f, 7.0f, -1.3f, -3.1f, 1.9f, -0.5f, -1.3f, -5.2f, 7.0f, 0.6f, -0.8f),
        new Headphones("Audio-Technica ATH-M40x",-3.2f, 3.7f, -1.6f, -4.3f, -0.3f, 2.8f, -0.5f, -0.1f, 3.3f, -0.6f, -12.0f),
        new Headphones("Audio-Technica ATH-M50x",-2.3f, -0.0f, 0.4f, -5.3f, 0.7f, 1.9f, -1.0f, 0.6f, 0.4f, 2.8f, -9.3f),
        new Headphones("AKG K240 MKII",-7.5f, 6.6f, 5.1f, -2.0f, -3.9f, -0.9f, 1.3f, 0.8f, 3.7f, -1.0f, 2.5f),
        new Headphones("Beyerdynamic DT 770 Pro (250 Ω)",-2.7f, -5.1f, -0.3f, -3.0f, 3.4f, -0.2f, -1.3f, 1.4f, 2.7f, -5.9f, -9.1f),
        new Headphones("Beyerdynamic DT 770 Pro (32 Ω)",-2.1f, 0.1f, -0.2f, -3.7f, 2.4f, 1.0f, 0.3f, 1.7f, 3.0f, -8.5f, -12.0f),
        new Headphones("Beyerdynamic DT 770 Pro (80 Ω)",-2.6f, -0.2f, -4.4f, -1.0f, 3.1f, -1.1f, -0.6f, -0.3f, 1.2f, -4.1f, -7.7f),
        new Headphones("Beyerdynamic DT 770 Pro",-2.5f, -4.1f, -1.4f, -1.8f, 2.6f, -0.4f, -0.5f, 0.1f, 3.2f, -4.1f, -10.2f),
        new Headphones("Beyerdynamic DT 990 Pro (250 Ω)",-5.3f, 5.3f, 0.6f, -2.1f, -1.6f, 2.2f, -0.8f, 0.9f, 2.4f, -2.1f, -8.7f),
        new Headphones("Beyerdynamic DT 990 Pro",-6.1f, 6.0f, 0.6f, -1.8f, -1.3f, 3.4f, 1.0f, 0.9f, 0.3f, -5.4f, -12.0f),
        new Headphones("KZ Sonata (0000)",-7.4f, 7.0f, 2.8f, -2.3f, -3.1f, 0.7f, 1.1f, -1.7f, 3.5f, 3.7f, -10.6f),
        new Headphones("KZ Sonata (0011)",-7.6f, 7.1f, 2.9f, -2.4f, -3.1f, 0.7f, 1.0f, -1.7f, 3.4f, 4.0f, -7.9f),
        new Headphones("KZ Sonata (1100)",-3.6f, 2.1f, -0.4f, -4.3f, -1.3f, 1.1f, 1.7f, -2.4f, 3.6f, 3.3f, -10.2f),
        new Headphones("KZ Sonata (1111)",-3.7f, 2.0f, -0.4f, -4.1f, -1.3f, 1.0f, 1.5f, -2.3f, 3.4f, 3.7f, -7.6f),
        new Headphones("Sennheiser HD 600",-7.5f, 6.9f, 3.3f, -1.1f, -1.6f, 0.6f, -0.8f, 0.1f, -1.0f, 3.9f, -6.5f),
        new Headphones("Superlux HD681",-7.6f, 6.9f, 3.5f, 2.0f, 0.6f, 1.9f, -1.7f, -0.8f, -0.6f, -3.1f, -6.3f),
    };
}


