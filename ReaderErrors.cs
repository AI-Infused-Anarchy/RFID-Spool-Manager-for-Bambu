// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Text.RegularExpressions;
using System.Threading;

partial class Reader {
    // Iceman pm3_cmd.h at da509461b. Unknown codes are preserved, never inferred.
    static string Meaning(int code){
        switch(code){
            case -1:return "Undefined error";
            case -2:return "Invalid argument";
            case -3:return "Unsupported device operation";
            case -4:return "Reader timeout";
            case -5:return "Operation aborted";
            case -6:return "Not implemented";
            case -7:return "RF transmission error";
            case -8:return "Input/output error";
            case -9:return "Buffer overflow";
            case -10:return "Client processing error";
            case -12:return "Memory allocation failed";
            case -13:return "File error";
            case -15:return "Initialization failed";
            case -16:return "Unexpected response";
            case -18:return "Tag communication failed";
            case -21:return "General operation failure (PM3_EFAILED). The client did not specify a cause";
            case -22:return "Partial result";
            case -24:return "CRC check failed";
            case -28:return "Required key unavailable";
            case -30:return "File missing";
            case -98:return "No data";
            default:return "Unrecognized client error";
        }
    }
    sealed class ClientExit:Failure {
        internal readonly bool Retryable;
        internal ClientExit(int code,string response):base("Iceman exit "+code+" (0x"+code.ToString("X8")+"). "+Meaning(code)+"."){
            Retryable=(code==-4||code==-7||code==-18||code==-21) &&
                !Regex.IsMatch(response,@"(?i)\b(auth\w*|denied|collision|multiple|partial|aborted|unsupported|mismatch|invalid|permission|changed)\b|UID\s*:|SAK\s*:|Magic capabilities|Magic Tag Information");
        }
    }
    static void Pause(CancellationToken token){
        if(token.WaitHandle.WaitOne(500))token.ThrowIfCancellationRequested();
    }
    static string InspectIdentity(Func<string> poll,CancellationToken token,Action<string> report){
        for(int i=1;;i++){
            token.ThrowIfCancellationRequested();
            try{
                return Identify(poll());
            }catch(Failure failure){
                var exit=failure as ClientExit;
                if(!(failure is NoTag) && (exit==null||!exit.Retryable))throw;
                int limit=exit==null?3:2;
                if(i>=limit){
                    if(exit!=null)throw new Failure("Tag detection stopped after "+i+" attempts. "+exit.Message);
                    throw;
                }
                report("Detecting tag "+(i+1)+"/"+limit+"…");
                Pause(token);
            }
        }
    }
}
