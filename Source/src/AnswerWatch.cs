namespace TkaScribe;
// 0.15.3.1: how long the recognizer has left waiting audio without an answer. Only time in which the PC was awake counts: every step between two
// looks adds at most LongestStep seconds. Before, two and a half minutes of sleep counted as a hang and a healthy recognizer was ended (2026-12-18).
internal sealed class AnswerWatch
{
    internal const double LongestStep=3;
    double last=double.NaN,silent;long seen=long.MinValue;
    // now: seconds of any steady clock; lastAnswer: changes with every answer. Returns the waiting seconds.
    internal double Feed(double now,long lastAnswer,bool waiting){
        double step=double.IsNaN(last)?0:Math.Clamp(now-last,0,LongestStep);last=now;
        if(!waiting||lastAnswer!=seen){seen=lastAnswer;silent=0;}else silent+=step;
        return silent;
    }
}
