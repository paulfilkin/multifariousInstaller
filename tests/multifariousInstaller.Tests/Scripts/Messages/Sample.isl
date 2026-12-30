; A sample message file written for the tests (TDD 4.5): a language of the script's own, beside the script.  It has
; every [LangOptions] entry the reader supports, a few of Default.isl's messages in other words, and custom messages.
; It is no real language; the rest of its texts are Default.isl's.

[LangOptions]
; A letter outside ASCII written as its code, as some message files have it: "Sample (échantillon)".
LanguageName=Sample (<00E9>chantillon)
LanguageID=$0809
LanguageCodePage=1252
DialogFontName=Segoe UI
DialogFontSize=9
DialogFontBaseScaleWidth=7
DialogFontBaseScaleHeight=15
WelcomeFontName=Segoe UI Semibold
WelcomeFontSize=14
RightToLeft=no
; Not used since Inno Setup 6.4, and still in older files.
TitleFontName=Arial
TitleFontSize=29
CopyrightFontName=Arial
CopyrightFontSize=8

[Messages]
SetupAppTitle=Set-up
ButtonNext=&Onwards >
ExitSetupMessage=Set-up has not finished.%n%nLeave it now?

[CustomMessages]
LaunchProgram=Start %1 now
SampleOnly=Only this language has this text
