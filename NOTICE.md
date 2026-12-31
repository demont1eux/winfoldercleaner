# Avisos de terceiros

## ResetExplode (MIT)

`src/Core/DiskSmart.cs` é adaptado de `DiskHealth.cs` e `DriveMap.cs` do projeto ResetExplode,
reescritos em C# 5 para Windows Forms (sem WPF e sem LibreHardwareMonitor).

    MIT License

    Copyright (c) 2026 Gustavo (GustavoReset)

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

## Bulk Crap Uninstaller (Apache License 2.0)

Os formatos de detecção de bibliotecas Steam (`libraryfolders.vdf` / `appmanifest_*.acf`),
listagem de pacotes Appx e heurísticas de proteção de sobras tiveram como referência de
estudo e comportamento o projeto Bulk Crap Uninstaller (`github.com/Klocman/Bulk-Crap-Uninstaller`),
licenciado sob a Apache License 2.0. Todo o código em `src/Core/` foi escrito em C# 5 puro para
este projeto, sem dependências externas.
