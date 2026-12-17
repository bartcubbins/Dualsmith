// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Windows.Win32.System.Com;

namespace Dualsmith.Controls.Pad3D;

/// <summary>
/// Owns Direct3D objects, which are raw pointers here. Each is released exactly once in reverse order, even if creation
/// fails halfway.
/// </summary>
internal sealed unsafe class ComObjects : IDisposable
{
    private readonly List<nint> _objects = [];

    public T* Add<T>(T* made) where T : unmanaged
    {
        _objects.Add((nint)made);
        return made;
    }

    public void Dispose()
    {
        for (var i = _objects.Count - 1; i >= 0; i--)
        {
            ((IUnknown*)_objects[i])->Release();
        }

        _objects.Clear();
    }
}
