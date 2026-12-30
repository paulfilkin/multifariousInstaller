; Included by Everything.iss: the installer's languages, and the sample's own texts in them.  The German has letters
; outside ASCII, and the file has no byte-order mark.

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
RunAtStartup=Start with Windows
NoteType=Sample Notes note
en.Options=Options:
de.Options=Optionen:
en.OpenNotes=Open .note files with Sample Notes
de.OpenNotes=.note-Dateien mit Sample Notes öffnen
