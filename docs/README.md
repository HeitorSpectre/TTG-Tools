# TTG Tools translation page

A small, static translation workspace for the language files in master/Languages.

## Enable GitHub Pages

The page is stored in the docs/ directory on branch feature/archive-unpacker-multi-open.

1. Open repository settings: https://github.com/danils0/TTG-Tools/settings/pages
2. Under Build and deployment, choose Deploy from a branch.
3. Select branch feature/archive-unpacker-multi-open and folder /docs.
4. Save the settings.

Expected address: https://danils0.github.io/TTG-Tools/

## Using the page

- The page loads the English source file from master/Languages/en.lang.
- It can open the existing language files from the same directory. Ukrainian (uk) starts as a new translation unless uk.lang already exists.
- Edit the text in the right column. The left column shows the English source and the stable key.
- The page saves a draft in the current browser's local storage.
- Use Download .lang to export a file. No account token or server is used by the page.
- Use Import .lang to continue an existing translation from a local file.
- Restore file from GitHub discards the browser draft and reloads the repository version.

## Add a translated file without Git

1. Download the completed file, for example uk.lang.
2. Open the Languages directory:
   https://github.com/danils0/TTG-Tools/tree/feature/archive-unpacker-multi-open/master/Languages
3. Choose Add file, then Upload files.
4. Upload the downloaded .lang file and commit it to feature/archive-unpacker-multi-open.

Keep keys on the left side of = unchanged. Translate only the value on the right. Preserve format placeholders such as {0} and the \n escape sequence.

## Implementation

- Plain HTML, CSS and JavaScript.
- No Node.js, npm, framework, backend, database or external library.
- Translation data is fetched from raw files in this repository.
- Drafts remain in the browser until the user exports the file.
