@echo off
rem Builds Preview.exe: the game's Reindeer.cs with stand-in Unity types, drawn to PNGs. Run from this folder.
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /optimize+ /define:CWMP_PREVIEW /out:Preview.exe /r:System.Drawing.dll Preview.cs Shim.cs ..\..\src\ColdWatersMP\Reindeer.cs
