// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

// BSMB0001 | salt(16) | IV(16) | AES-256-CBC ciphertext | HMAC-SHA256.
// Only the authenticated, versioned payload is parsed. No plaintext temp files.
static class BackupEnvelope {
    internal const int Limit=48*1024*1024;
    static readonly byte[] Magic=Encoding.ASCII.GetBytes("BSMB0001");
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("bcrypt.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int BCryptOpenAlgorithmProvider(out IntPtr h,string name,string provider,int flags);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("bcrypt.dll")]
    static extern int BCryptCloseAlgorithmProvider(IntPtr h,int flags);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("bcrypt.dll")]
    static extern int BCryptDeriveKeyPBKDF2(IntPtr h,byte[] password,int plen,byte[] salt,int slen,
        ulong iterations,[Out] byte[] output,int len,int flags);
    static void Check(int status){if(status!=0)throw new CryptographicException();}
    static byte[] Derive(string password,byte[] salt){
        byte[] input=new UTF8Encoding(false,true).GetBytes(password);
        var key=new byte[64];
        IntPtr h=IntPtr.Zero;
        try{
            Check(BCryptOpenAlgorithmProvider(out h,"SHA256",null,8));
            Check(BCryptDeriveKeyPBKDF2(h,input,input.Length,salt,salt.Length,600000,key,key.Length,0));
            return key;
        }finally{
            Array.Clear(input,0,input.Length);
            if(h!=IntPtr.Zero)BCryptCloseAlgorithmProvider(h,0);
        }
    }
    internal static byte[] Transform(byte[] input,string password,bool encrypt){
        if(password.Length<12 || password.Length>256)throw new ArgumentException();
        if(input.Length>Limit+72)throw new InvalidDataException();
        var salt=new byte[16];var iv=new byte[16];
        if(encrypt){
            using(var rng=RandomNumberGenerator.Create()){rng.GetBytes(salt);rng.GetBytes(iv);}
        }else{
            if(input.Length<88 || (input.Length-72)%16!=0 || !input.Take(8).SequenceEqual(Magic))
                throw new InvalidDataException();
            Buffer.BlockCopy(input,8,salt,0,16);Buffer.BlockCopy(input,24,iv,0,16);
        }
        var key=Derive(password,salt);
        var aesKey=key.Take(32).ToArray();var macKey=key.Skip(32).ToArray();
        Array.Clear(key,0,key.Length);
        try{
            using(var mac=new HMACSHA256(macKey))
            using(var aes=Aes.Create()){
                aes.Mode=CipherMode.CBC;aes.Padding=PaddingMode.PKCS7;
                if(!encrypt){
                    var tag=mac.ComputeHash(input,0,input.Length-32);
                    int diff=0;
                    for(int i=0;i<32;i++)diff|=tag[i]^input[input.Length-32+i];
                    if(diff!=0)throw new CryptographicException();
                    using(var dec=aes.CreateDecryptor(aesKey,iv))
                        return dec.TransformFinalBlock(input,40,input.Length-72);
                }
                using(var enc=aes.CreateEncryptor(aesKey,iv)){
                    var cipher=enc.TransformFinalBlock(input,0,input.Length);
                    var result=new byte[72+cipher.Length];
                    Magic.CopyTo(result,0);salt.CopyTo(result,8);iv.CopyTo(result,24);
                    cipher.CopyTo(result,40);
                    mac.ComputeHash(result,0,result.Length-32).CopyTo(result,result.Length-32);
                    return result;
                }
            }
        }finally{Array.Clear(aesKey,0,32);Array.Clear(macKey,0,32);}
    }
}
