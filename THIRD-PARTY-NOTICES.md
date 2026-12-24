# Third-party notices

RightDock includes the following third-party components and assets.

## Lucide icons

The outline icon path data in `IconCatalog.cs` is generated from
[Lucide](https://lucide.dev/), which is distributed under the ISC License and builds on
Feather (MIT). The generator is `tools/gen-icons.js`; `tools/lucide-icon-nodes.json`
contains the source nodes.

ISC License

Copyright (c) 2022, Lucide Contributors

Permission to use, copy, modify, and/or distribute this software for any purpose with or
without fee is hereby granted, provided that the above copyright notice and this
permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH REGARD TO
THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS. IN NO
EVENT SHALL THE AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL
DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER
IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF OR IN
CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.

Feather is distributed under the MIT License, Copyright (c) 2013-2022 Cole Bemis.

## Windows SDK projections for .NET

`Microsoft.Windows.SDK.NET.dll` and `WinRT.Runtime.dll` let RightDock use the text reader that
is part of Windows. They come from Microsoft's `Microsoft.Windows.SDK.NET.Ref` package, which
the .NET SDK adds to the build, under the
[Windows SDK license](https://aka.ms/WinSDKLicenseURL).

## Microsoft.Data.Sqlite

`Microsoft.Data.Sqlite` 10.0.16 is distributed by the .NET Foundation under the MIT
License. SQLite itself is in the public domain. The `e_sqlite3` native library is copied
into the publish output by NuGet.

MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy of this
software and associated documentation files (the "Software"), to deal in the Software
without restriction, including without limitation the rights to use, copy, modify,
merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or
substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.