// SPDX-License-Identifier: GPL-3.0-only
using System;

static class PacingTests {
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    static void Main(){
        for(int goal=PacingPlan.MinTarget;goal<=PacingPlan.MaxTarget;goal++){
            for(int rate=2;rate<=6;rate++){
                int limit=PacingPlan.BaseLimit(goal,rate);
                Check(limit*rate<=goal&&(limit+1)*rate>goal,"integer ceiling");
            }
        }
        Check(PacingPlan.BaseLimit(120,1)==0&&PacingPlan.BaseLimit(120,7)==0&&
            PacingPlan.BaseLimit(0,3)==0,"no usable multiplier or refresh rate");
        var p=new PacingPlan();
        foreach(int original in new[]{-1,0,27,52,90}){
            int value=original;
            foreach(int requested in new[]{60,40,30,75,45}){
                value=p.Update(value,requested);
                Check(value==(original>0?Math.Min(original,requested):requested),"honour initial limit");
                Check(value==p.Update(value,requested),"steady");
            }
            Check(p.Update(value,0)==original&&p.Limit==0,"restore");
            Check(p.Update(37,0)==37,"idempotent release");
        }
        Check(p.Update(-1,40)==40&&p.Update(51,40)==51&&p.Conflict,"external change");
        Check(p.Update(51,0)==51&&p.Update(51,30)==51,"never fight external limiter");
        p.Rearm();
        Check(p.Update(51,30)==30&&p.Update(46,0)==46&&p.Conflict,"external change on release");
        var proof=new OutputProof();
        proof.Reset(10);
        Check(!proof.Streamline(10,2,2,true,1,1,1000),"old sample");
        Check(proof.Streamline(11,2,2,true,30,500,1000),"live output");
        Check(!proof.Streamline(12,1,2,true,60,1000,1000),"single frame");
        Check(!proof.Streamline(13,2,2,false,90,1500,1000),"failed");
        Check(!proof.Streamline(13,2,2,true,91,1510,1000),"no stale recovery");
        Check(!proof.Streamline(14,2,3,true,120,2000,1000),"mismatch");
        Check(proof.Streamline(15,3,3,true,150,2500,1000),"new rate");
        Check(!proof.Streamline(15,3,3,true,241,3900,1000),"stopped submitting");
        Check(proof.Streamline(16,3,3,true,250,4000,1000),"resumed");
        Check(!proof.Streamline(16,3,3,true,251,9100,1000),"stale wall clock");
        proof.Reset(0);
        Check(!proof.Dxgi(2,30,1000,1000,990,10,1),"need full interval");
        Check(proof.Dxgi(2,75,2000,1000,1990,100,1),"DXGI 2x");
        Check(!proof.Dxgi(2,120,3000,1000,2990,145,1),"no generated frames");
        Check(!proof.Dxgi(2,165,4000,1000,3990,235,2),"swap chain change");
        Check(proof.Dxgi(2,210,5000,1000,4990,325,2),"new swap chain");
        Check(!proof.Dxgi(2,220,5600,1000,4990,325,2),"stale snapshot");
        Check(!proof.Dxgi(2,230,6000,1000,5990,uint.MaxValue-30,2),"fresh start");
        Check(proof.Dxgi(2,275,7000,1000,6990,59,2),"counter wrap");
        Check(!proof.Dxgi(2,320,8000,1000,7990,1,2),"counter reset");
        Console.WriteLine("PASS pacing targets 60..480, 2..6x, ownership and restoration, Streamline and DXGI validity");
    }
}
