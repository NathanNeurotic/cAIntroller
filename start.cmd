@echo off
rem Keeps the controller running. If you have several serial ports, run: start.cmd COM5
title cAIntroller
"%~dp0caintroller.exe" serve %1
pause
