package eu.zycle.zsim.files;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Context;
import android.database.Cursor;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;
import android.webkit.MimeTypeMap;

import java.io.File;
import java.io.FileNotFoundException;
import java.io.IOException;
import java.util.List;

/**
 * Hands the app's own files to other apps for SHARE, read-only and only for the moment Android grants
 * (FLAG_GRANT_READ_URI_PERMISSION). A small provider of our own in place of AndroidX's FileProvider, so the build needs
 * no library. It serves files under the app's files and cache folders only (Unity's persistentDataPath and
 * temporaryCachePath): content://&lt;package&gt;.zsimfiles/&lt;root&gt;/&lt;path&gt;, where root is 0 for the external
 * files folder, 1 for the internal one, 2 and 3 for the caches. Not exported; nothing can write through it.
 */
public final class ZsimFileProvider extends ContentProvider {
    private static final String[] COLUMNS = { OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE };

    static String authority(Context context) {
        return context.getPackageName() + ".zsimfiles";
    }

    private static File[] roots(Context context) {
        return new File[] { context.getExternalFilesDir(null), context.getFilesDir(), context.getExternalCacheDir(), context.getCacheDir() };
    }

    /** The content URI for a file under one of the roots; null for any other file. */
    static Uri uriFor(Context context, File file) throws IOException {
        String path = file.getCanonicalPath();
        File[] roots = roots(context);
        for (int i = 0; i < roots.length; i++) {
            if (roots[i] == null) {
                continue;
            }

            String root = roots[i].getCanonicalPath();
            if (path.startsWith(root + File.separator)) {
                Uri.Builder builder = new Uri.Builder().scheme("content").authority(authority(context)).appendPath(Integer.toString(i));
                for (String part : path.substring(root.length() + 1).split(File.separator.equals("\\") ? "\\\\" : File.separator)) {
                    builder.appendPath(part);
                }

                return builder.build();
            }
        }

        return null;
    }

    private File fileFor(Uri uri) throws FileNotFoundException {
        List<String> parts = uri.getPathSegments();
        Context context = getContext();
        if (context == null || parts.size() < 2) {
            throw new FileNotFoundException(uri.toString());
        }

        try {
            int index = Integer.parseInt(parts.get(0));
            File[] roots = roots(context);
            if (index < 0 || index >= roots.length || roots[index] == null) {
                throw new FileNotFoundException(uri.toString());
            }

            File file = roots[index];
            for (int i = 1; i < parts.size(); i++) {
                file = new File(file, parts.get(i));
            }

            // No way out of the root (no "..").
            String root = roots[index].getCanonicalPath();
            if (!file.getCanonicalPath().startsWith(root + File.separator) || !file.isFile()) {
                throw new FileNotFoundException(uri.toString());
            }

            return file;
        } catch (NumberFormatException | IOException e) {
            throw new FileNotFoundException(uri.toString());
        }
    }

    @Override
    public boolean onCreate() {
        return true;
    }

    @Override
    public Cursor query(Uri uri, String[] projection, String selection, String[] selectionArgs, String sortOrder) {
        File file;
        try {
            file = fileFor(uri);
        } catch (FileNotFoundException e) {
            return null;
        }

        String[] columns = projection != null ? projection : COLUMNS;
        MatrixCursor cursor = new MatrixCursor(columns, 1);
        Object[] row = new Object[columns.length];
        for (int i = 0; i < columns.length; i++) {
            if (OpenableColumns.DISPLAY_NAME.equals(columns[i])) {
                row[i] = file.getName();
            } else if (OpenableColumns.SIZE.equals(columns[i])) {
                row[i] = file.length();
            }
        }

        cursor.addRow(row);
        return cursor;
    }

    @Override
    public String getType(Uri uri) {
        String name = uri.getLastPathSegment();
        int dot = name != null ? name.lastIndexOf('.') : -1;
        if (dot >= 0) {
            String extension = name.substring(dot + 1).toLowerCase(java.util.Locale.ROOT);
            String type = MimeTypeMap.getSingleton().getMimeTypeFromExtension(extension);
            if (type != null) {
                return type;
            }
        }

        return "application/octet-stream";
    }

    @Override
    public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        if (!"r".equals(mode)) {
            throw new FileNotFoundException("read only");
        }

        return ParcelFileDescriptor.open(fileFor(uri), ParcelFileDescriptor.MODE_READ_ONLY);
    }

    @Override
    public Uri insert(Uri uri, ContentValues values) {
        throw new UnsupportedOperationException("read only");
    }

    @Override
    public int delete(Uri uri, String selection, String[] selectionArgs) {
        throw new UnsupportedOperationException("read only");
    }

    @Override
    public int update(Uri uri, ContentValues values, String selection, String[] selectionArgs) {
        throw new UnsupportedOperationException("read only");
    }
}
