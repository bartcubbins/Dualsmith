# AppImage runtime

The [AppImage runtime](https://github.com/AppImage/type2-runtime) starts the app out of its single file. It is only in the AppImage, not in the .deb. It is used unchanged, version 20251108, and contains [musl](https://musl.libc.org), [libfuse](https://github.com/libfuse/libfuse), [squashfuse](https://github.com/vasi/squashfuse), [Zstandard](https://github.com/facebook/zstd) and [zlib](https://zlib.net). Their licences are in `appimage-notices.txt` beside this file. The source and the steps to build it with another libfuse are at the first link.

```text
MIT License

Copyright (c) 2004-23 probonopd

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
