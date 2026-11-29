# Third-party notices

InteractiveAutoCodeGen itself is licensed under the [MIT License](LICENSE).

## .NET (dotnet/runtime and dotnet/aspnetcore)

The tests in `tests/InteractiveAutoCodeGen.Tests/Ported/` and the types in `tests/TestClient/Ported/` port test scenarios
from these repositories. They adapt the scenarios to run against the generated proxy and endpoints, rather than copying
the original test code.

- [dotnet/runtime](https://github.com/dotnet/runtime):
  - `src/libraries/System.Text.Json/tests/Common/`
  - `src/libraries/System.Net.Http.Json/tests/FunctionalTests/`
- [dotnet/aspnetcore](https://github.com/dotnet/aspnetcore):
  - `src/Http/Http.Extensions/test/`
  - `src/Security/Authorization/test/`

The original files carry this notice: "Licensed to the .NET Foundation under one or more agreements. The .NET Foundation
licenses this file to you under the MIT license." That license follows:

```
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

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
