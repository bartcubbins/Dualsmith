# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

# Compiles the shaders of the 3D model with the compiler included in Windows. Called by Shaders.targets when they have
# changed. Every function whose name ends with VS or PS is compiled to a file of that name.
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Output
)

$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

public static class ShaderCompiler
{
    [ComImport, Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IBlob
    {
        [PreserveSig] IntPtr GetBufferPointer();
        [PreserveSig] IntPtr GetBufferSize();
    }

    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Unicode)]
    private static extern int D3DCompileFromFile(
        string file, IntPtr defines, IntPtr include, [MarshalAs(UnmanagedType.LPStr)] string entry,
        [MarshalAs(UnmanagedType.LPStr)] string target, uint flags, uint effectFlags, out IBlob code,
        out IBlob messages);

    private static byte[] Bytes(IBlob blob)
    {
        var bytes = new byte[(int)blob.GetBufferSize()];
        Marshal.Copy(blob.GetBufferPointer(), bytes, 0, bytes.Length);
        return bytes;
    }

    public static byte[] Compile(string file, string entry, string target)
    {
        IBlob code, messages;
        var result = D3DCompileFromFile(
            file, IntPtr.Zero, IntPtr.Zero, entry, target, 0, 0, out code, out messages);
        if (result >= 0) return Bytes(code);

        throw new Exception(messages == null
            ? entry + ": 0x" + result.ToString("X8")
            : System.Text.Encoding.UTF8.GetString(Bytes(messages)).TrimEnd('\0'));
    }
}
"@

$names = [regex]::Matches((Get-Content $Source -Raw), '(?m)^\w+ (\w*(VS|PS))\(')
$shaders = foreach ($name in $names) {
    $entry = $name.Groups[1].Value
    $target = $name.Groups[2].Value.ToLowerInvariant() + '_5_0'
    @{ Name = $entry; Code = [ShaderCompiler]::Compile($Source, $entry, $target) }
}

# Copied at the end, so that a compile error does not leave a partial result.
New-Item -ItemType Directory -Force $Output | Out-Null
foreach ($shader in $shaders) {
    [IO.File]::WriteAllBytes((Join-Path $Output "$($shader.Name).cso"), $shader.Code)
}
