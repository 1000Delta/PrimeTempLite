using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using PrimeTempLite;

static class ScreenSenderTests {
 sealed class Write {public long At,Finished;public byte[] Frame;}
 sealed class Sink {
  internal readonly Stopwatch Clock=Stopwatch.StartNew();internal readonly object Gate=new object();
  internal readonly List<Write> Writes=new List<Write>();internal int Opens,Closes,FailNext,Busy,MaxBusy,Competing;
  internal IDisplayTransport Open(){Interlocked.Increment(ref Opens);return new Transport(this);}
  internal Write[] Snapshot(){lock(Gate)return Writes.ToArray();}
 }
 sealed class Transport:IDisplayTransport {
  readonly Sink sink;internal Transport(Sink s){sink=s;}
  public void Send(byte[] frame){
   int active=Interlocked.Increment(ref sink.Busy);sink.MaxBusy=Math.Max(sink.MaxBusy,active);
   try{long at=sink.Clock.ElapsedMilliseconds;Thread.Sleep(20);if(Interlocked.Exchange(ref sink.FailNext,0)!=0)throw new System.IO.IOException("Injected USB failure");lock(sink.Gate)sink.Writes.Add(new Write{At=at,Finished=sink.Clock.ElapsedMilliseconds,Frame=frame});}
   finally{Interlocked.Decrement(ref sink.Busy);}
  }
  public void Dispose(){Interlocked.Increment(ref sink.Closes);}
 }
 static void Check(bool value,string message){if(!value)throw new Exception(message);}
 static void Until(Func<bool> condition,int ms,string message){Stopwatch clock=Stopwatch.StartNew();while(!condition()&&clock.ElapsedMilliseconds<ms)Thread.Sleep(10);Check(condition(),message);}
 static int Content(Sink sink,byte[] black){return sink.Snapshot().Count(x=>x.Frame!=black);}
 public static void Run(){
  byte[] black=new byte[]{0},first=new byte[]{1},second=new byte[]{2};Sink sink=new Sink();
  using(ScreenSender sender=new ScreenSender(black,sink.Open,()=>Volatile.Read(ref sink.Competing)!=0)){
   sender.Start();sender.Publish(first);Until(()=>Content(sink,black)>0,1500,"Initial frame missing");
   // The producer is blocked for a complete 10-second render interval. USB must keep running.
   using(ManualResetEvent release=new ManualResetEvent(false)){
    Thread producer=new Thread(()=>{release.WaitOne();sender.Publish(second);});producer.Start();
    Thread.Sleep(10100);Write[] cached=sink.Snapshot().Where(x=>x.Frame!=black).ToArray();
    Check(cached.Length>=18,"A 10-second producer stall interrupted the keepalive");
    Check(cached.All(x=>x.Frame==first),"Keepalive fabricated a new rendered frame");
    for(int i=1;i<cached.Length;i++)Check(cached[i].At-cached[i-1].At<1200,"Keepalive deadline drifted during producer stall");
    release.Set();Check(producer.Join(1500),"Producer did not finish");
   }
   Until(()=>sink.Snapshot().Any(x=>x.Frame==second),1500,"Newly rendered frame not delivered");
   int before=sink.Opens;
   Check(sender.ResetScreen()&&!sender.ResetScreen(),"Reset was not coalesced");
   Check(sink.Snapshot().Last().Frame==black&&sink.Closes==before,"Reset did not blank and release");
   int waiting=sink.Snapshot().Length;
   Thread.Sleep(2150);Check(sink.Snapshot().Length==waiting,"Cached content replayed during reset");
   sender.Publish(first);Until(()=>sender.ResetCount==1,1500,"Reset did not complete");
   Check(sink.Opens==before+1&&sink.Snapshot().Last().Frame==first,"Reset did not send fresh frame");
   long previous=sender.Frames;sender.SetEnabled(false);Check(sender.Frames==previous+1,"Display off did not send exactly one black frame");
   Check(!sender.ResetScreen(),"Reset while asleep");
   int off=sink.Snapshot().Length;sender.Publish(first);Thread.Sleep(700);Check(sink.Snapshot().Length==off,"USB wrote while display was off");
   sender.SetEnabled(true);Thread.Sleep(650);Check(sink.Snapshot().Length==off,"Resume replayed an obsolete pre-sleep frame");
   sender.Publish(second);Until(()=>sink.Snapshot().Length>off,1500,"Display resume did not reopen USB");
   // Incoming renders can coalesce, but must not create a burst of adjacent writes.
   for(int i=0;i<100;i++)sender.Publish(i==99?first:second);
   Until(()=>sink.Snapshot().Last().Frame==first,1500,"Latest frame lost in mailbox");
   Interlocked.Exchange(ref sink.Competing,1);Until(()=>sender.Competing,1800,"InfoHub handover not detected");
   Check(!sender.ResetScreen(),"Reset during InfoHub handover");
   int paused=sink.Snapshot().Length;Thread.Sleep(650);Check(sink.Snapshot().Length==paused,"Continued streaming after InfoHub handover");
   Interlocked.Exchange(ref sink.Competing,0);Until(()=>!sender.Competing,1800,"InfoHub exit not detected");
   Thread.Sleep(550);Check(sink.Snapshot().Length==paused,"InfoHub exit replayed an old frame");
   sender.Publish(first);Until(()=>sink.Snapshot().Length>paused,1500,"InfoHub exit did not resume new content");
   Interlocked.Exchange(ref sink.FailNext,1);Until(()=>sender.Error.Length>0,1500,"USB failure not surfaced");
   int afterFailure=sink.Snapshot().Length,connections=sink.Opens;
   Until(()=>sink.Opens>connections&&sink.Snapshot().Length>afterFailure,4500,"USB failure lost cached frame or did not reconnect");
   Check(sender.Error.Length==0,"Recovered sender retained stale error");Check(sender.Frames==sink.Snapshot().Length,"Failed writes counted as completed frames");
   sender.Dispose();int stopped=sink.Snapshot().Length;sender.Publish(second);sender.SetEnabled(true);Thread.Sleep(550);
   Check(sink.Snapshot().Length==stopped,"Sender wrote after disposal");
  }
  Write[] all=sink.Snapshot();Check(all.Last().Frame==black,"Exit did not send black frame");
  Check(sink.Opens==sink.Closes&&sink.MaxBusy==1,"USB ownership leaked or sends overlapped");
  for(int i=1;i<all.Length;i++)Check(all[i].At-all[i-1].Finished>=28,"Frame/blank spacing fell below 30ms tolerance");
  Console.WriteLine("PASS: independent 500ms USB heartbeat during 10s producer stall; coalescing, pause/resume, InfoHub handover, retry, shutdown, minimum frame spacing. Simulated transport only.");
 }
}
