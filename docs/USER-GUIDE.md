# Orbit Wheel user guide

## The gesture

1. Start dragging a file from File Explorer or the desktop.
2. While dragging, tap **Shift** once (press and release). The **Convert** wheel opens under the pointer.
3. Tap again for **File tools**, then **Create**, then **Actions**. The dots under the middle show which wheel is open.
4. Release the file on a sector. Release on the middle, or press Escape, to cancel.

Nothing is held at release, so dropping somewhere else does exactly what a normal drag would do.

**Options:** hover over an action such as Resize or Compress for half a second. Its presets open as a ring. Release on one, or hover over Back. The last preset you used becomes the default.

**More:** when a file has more than 8 actions, hover over More to see the rest.

## The Create wheel

Makes something new from your file. The original is never changed.

| Drag | Create |
| --- | --- |
| A video | **GIF** (first 30 s; small, medium or large), **Sticker** (animated WebP, 512 px, first 6 s), **Boomerang** (first 2 s forwards and back, three times), **Contact sheet** (frames from the whole video in a grid), **Waveform** picture of the soundtrack |
| A photo | **Black & white**, **Vintage** (faded film), **Polaroid**, **Background** (opens an editor, see below), **Color palette** (main colors with hex codes), **Icon set** (Windows .ico, favicon, and 512, 192 and 180 px app icons in a folder) |
| Two or more photos | **Collage** (square tiles in a grid), **Slideshow** (1080p video with a slow zoom and fades; 2, 3 or 5 s per photo) |
| Audio | **Waveform** picture, **Waveform video** (720p, ready to post) |

## Editors: Crop and Background

Two actions open a small editor after you drop, with a live preview. Nothing is saved until you press Crop or Save; Cancel or Escape closes it with no changes.

**Crop** (File tools wheel, one picture): drag the frame, its edges or its corners, or drag inside it to move it. Pick a shape (Free, Original, 1:1, 4:3, 3:4, 16:9, 9:16) or type the width and height in pixels and press Enter. With the frame selected, arrow keys move it and Shift with arrow keys resizes it. The result is saved as "name (cropped)"; HEIC photos are saved as JPG. The photo is turned upright first, so what you frame is what you get.

**Background** (Create wheel): puts the picture on a backdrop, made for screenshots and sharing. Choose a blurred copy of the picture, a gradient, a solid color or transparent; set the padding, corner rounding and shadow; and pick a shape (Auto, 1:1, 4:5, 16:9, 9:16). Shapes add room around the picture rather than cutting it. The result is a PNG named "name (background)", up to 5000 pixels on its longest side. Drop several pictures and the same look applies to all of them; your last settings come back next time.

## Look and feel

The wheel is made of frosted glass: it blurs and tints whatever is behind it. Over a dark desktop it's very clear; over a bright window it frosts more, so the text always stays readable. The glass turns solid when Windows' transparency effects or high contrast are on.

The wheel takes the color of the file you drag (images teal, video purple, audio orange, documents blue, PDF red), shows the file's thumbnail in the middle, and opens with a short animation. When a job succeeds, a small burst plays where you dropped the file. The app's windows (Settings, the drop window, jobs, the editors) and the tray menu share the wheel's look: light or dark like Windows, with the wheel's colors.

Change these in **Settings > Wheel**: glass, colors by file type, animations, thumbnail, and an optional sound. Animations also stay off when they're off in Windows (Settings > Accessibility > Visual effects).

## Other ways in

- **Right-click** a file and choose Orbit Wheel actions. On Windows 11 it is under Show more options.
- **Send to** > Orbit Wheel.
- **Tray icon:** click it to open the drop window, then drop files or choose them.
- **Keyboard:** select files in File Explorer and press Win+Shift+O. Type to filter, then press Enter.

## Where results go

- `photo.png` converted to WebP becomes `photo.webp`, in the same folder.
- Same-format edits add the action name, for example `photo (resized).png`.
- If the name is taken: `photo (2).webp`. Existing files are never overwritten.
- If the folder can't be written to, results go to Documents\Orbit Wheel. You can change this in Settings > Output.

## Notes on some formats

- **iPhone photos (HEIC):** convert to JPG, PNG, WebP and others. Resize, Rotate and Strip metadata save the result as JPG, because HEIC can't be written.
- **PowerPoint:** PPTX, PPT and ODP convert to PDF, PPTX or ODP. Animations and embedded media are not kept in the PDF.
- **PDF to images:** each page becomes a PNG or JPG in a new folder. Screen quality is 150 dpi; hover for Print (300 dpi).
- **PDF to Word:** the text is kept, but each line becomes a text box, so it's good for copying text and hard to edit. Scanned PDFs have no text to extract.

## When something fails

The card under the pointer explains what happened and what to do next, with a code such as ORB-2001. Open **Jobs** from the tray for details. Your original file is never changed.

| Code | Meaning |
| --- | --- |
| ORB-1001 | The app you dragged from didn't share a file path. Use the drop window or right-click. |
| ORB-1003 | The file's contents don't match its extension, so it was not processed. |
| ORB-2001 | The engine for this action isn't installed (see Settings > Engines). |
| ORB-2002 | The engine reported an error; the file may be damaged or use an unsupported codec. |
| ORB-2003 | The job hit its memory or time limit. |
| ORB-2004 | A bundled engine failed its integrity check. Reinstall Orbit Wheel. |
| ORB-2005 | The file is password-protected. Remove the password in its original app, then try again. |
| ORB-3001 | The result failed validation and was discarded. |
| ORB-3003 | An archive tried to write outside its folder; extraction stopped. |
| ORB-4001 | Not enough disk space. |

## Pausing

Right-click the tray icon and choose **Pause wheel for 1 hour** or **Pause wheel until restart**.
