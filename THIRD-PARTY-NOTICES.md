# Third-party components

Clean PDF uses PDFsharp 6.2.4, Copyright (c) 2005-2026 empira Software GmbH, Troisdorf (Cologne Area), Germany, under the MIT License. Project: https://github.com/empira/PDFsharp. This app pins that release; later PDFsharp releases may have different licensing.

The following Microsoft components are also used under the MIT License. Copyright (c) .NET Foundation and Contributors:

- Microsoft.Extensions.Logging.Abstractions 8.0.3
- Microsoft.Extensions.DependencyInjection.Abstractions 8.0.2
- System.Security.Cryptography.Pkcs 8.0.2 (used by the core library; the Windows app may use the assembly supplied by the .NET Desktop Runtime)

The published package includes their upstream license and third-party notice files when available, in `licenses`. The .NET Desktop Runtime is installed separately; its own notices apply.

The MIT License (PDFsharp)

Copyright (c) 2005-2026 empira Software GmbH, Troisdorf (Cologne Area), Germany

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
