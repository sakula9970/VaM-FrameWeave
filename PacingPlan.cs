// SPDX-License-Identifier: GPL-3.0-only
using System;

// Never use the already limited frame rate as a measure of spare GPU capacity.
// The requested ceiling depends only on the display target and confirmed rate.
internal sealed class PacingPlan {
    internal const int MinTarget=60,MaxTarget=480;
    internal static int BaseLimit(int target,int rate){
        return rate>=2&&rate<=6&&target>=rate*10?target/rate:0;
    }
    int original,written;
    internal bool Conflict {get;private set;}
    internal int Limit {get;private set;}
    // Return the value to leave in Unity. Only restore a value we still own.
    internal int Update(int current,int requested){
        if(Limit!=0&&current!=written){
            Conflict=true;
            Limit=0;
        }
        if(Conflict)return current;
        if(requested<=0){
            if(Limit==0)return current;
            Limit=0;
            return original;
        }
        if(Limit==0)original=current;
        Limit=original>0?Math.Min(original,requested):requested;
        written=Limit;
        return written;
    }
    internal void Rearm(){Conflict=false;}
}

// Streamline publishes roughly every 30 submissions. A stale or single-frame
// reading must not keep the game capped while interpolation is suspended.
internal sealed class OutputProof {
    int serial,frame;
    long stamp;
    uint count,epoch;
    bool confirmed;
    internal void Reset(int sample){
        serial=sample;
        confirmed=false;
        stamp=0;
    }
    internal bool Streamline(int sample,int frames,int expected,bool ok,int now,long time,long hz){
        if(sample!=serial){
            serial=sample;
            frame=now;
            stamp=time;
            confirmed=ok&&frames==expected&&frames>1;
        }
        if(!ok||frames!=expected||now-frame>90||time-stamp>5*hz)confirmed=false;
        return confirmed;
    }
    // FSR and stock XeSS have no SL telemetry. Compare a complete DXGI window
    // with the corresponding Unity frames, rejecting resets and stale snapshots.
    internal bool Dxgi(int expected,int now,long time,long hz,long presentTime,uint presents,uint generation){
        if(presentTime<=0||time-presentTime>hz/2||presentTime>time+hz/10){
            Reset(0);return false;
        }
        if(stamp!=0&&epoch==generation&&presentTime>=stamp&&presentTime-stamp<=2*hz){
            int rendered=now-frame;
            if(presentTime-stamp<hz||rendered<10)return confirmed;
            uint delta=unchecked(presents-count);
            confirmed=Math.Abs((double)delta/rendered-expected)<=.32;
        }else confirmed=false;
        epoch=generation;stamp=presentTime;count=presents;frame=now;
        return confirmed;
    }
}
