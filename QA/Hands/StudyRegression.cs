using System;
using static CardboardXR.Demos.I10StudyMath;

static class StudyRegression {
    static void Close(double value, double expected) {
        if(!double.IsFinite(value) || Math.Abs(value-expected)>1e-7)
            throw new Exception($"Expected {expected}, got {value}");
    }
    static void Main() {
        Close(Height(5,0,0,1),5);
        Close(Height(5,0,0,2),20);
        Close(Height(5,0,0,2,2),40);
        Close(Height(-5,1,-2,2),-20);
        Console.WriteLine("PASS SIM y=5x² x=1 -> 5, x=2 -> 20, surface 40, negative -20");
        int[] counts=new int[13];
        for(int a=1;a<=6;a++)for(int b=1;b<=6;b++)counts[a+b]++;
        for(int i=2;i<=12;i++)Close(Ways(i),counts[i]);
        Close(UpFace(0,1,0),1); Close(UpFace(0,-1,0),6);
        Close(UpFace(1,0,0),2); Close(UpFace(-1,0,0),5);
        Close(UpFace(0,0,1),3); Close(UpFace(0,0,-1),4);
        Console.WriteLine("PASS SIM 36 ordered dice throws, 6 upward face normals");
        foreach(double m in new[]{.4,1,1.6,2}) {
            Close(Pendulum(m,2*Math.PI*Math.Sqrt(m/9.81)),.15);
            Close(PulleyAcceleration(m,m),0);
            Close(InclineForce(m,Math.PI/6),4.905*m);
            var v=AfterImpact(m,1,2,-.3);
            Close(m*v.left+v.right,2*m-.3);
            Close(m*v.left*v.left+v.right*v.right,4*m+.09);
        }
        Close(ImageDistance(.15,.3),.3);
        Close(ImageDistance(.15,.1),-.3);
        if(!double.IsPositiveInfinity(ImageDistance(.15,.15)))throw new Exception("focus");
        Close(Emf(250,.01,.2,Math.PI,.5),Math.PI*.5);
        var arrival=Seismic(30,40);
        Close(arrival.p,50/6d); Close(arrival.s,50/3.5);
        Console.WriteLine("PASS SIM period, pulley, incline, momentum/energy, optics, induction, seismic P/S");
    }
}
