@echo off
setlocal
cd /d "%~dp0.."
set "compiler=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
set "testDir=%TEMP%\BlinkChecks-%RANDOM%-%RANDOM%"
mkdir "%testDir%" || exit /b 1
for %%T in (TaskStoreChecks LanguageChecks ChecklistChecks ProfileChecks OllamaChecks MotionChecks ConversationMotionChecks PetInteractionChecks ConversationViewChecks HistoryViewChecks) do (
    "%compiler%" /nologo /codepage:65001 /win32manifest:Blink.manifest /main:%%T /out:"%testDir%\%%T.exe" /reference:System.Net.Http.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /resource:assets\chimes\soft-bell.wav,Blink.Chimes.soft-bell.wav /resource:assets\chimes\glass-bloom.wav,Blink.Chimes.glass-bloom.wav /resource:assets\chimes\gentle-drop.wav,Blink.Chimes.gentle-drop.wav /resource:assets\chimes\warm-mallet.wav,Blink.Chimes.warm-mallet.wav ReminderDot.cs ReminderTray.cs ReminderChimes.cs Tasks.cs Checklist.cs PetProfile.cs PetPersonality.cs Language.cs TaskCommands.cs PetArtwork.cs ConversationMotion.cs tests\*.cs || exit /b 1
    "%testDir%\%%T.exe" "%testDir%" || exit /b 1
)
