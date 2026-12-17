package eu.zycle.zsim.files;

import android.app.Activity;
import android.content.ClipData;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Context;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Environment;
import android.provider.MediaStore;

import java.io.File;
import java.io.FileInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;

/**
 * Files in and out of ZSim's private folder on Android. The app's own files live in
 * Android/data/&lt;package&gt;/files, which Android 11 and later hide from file managers, so the rider cannot reach a ride's
 * FIT file or a .zwo there. SAVE copies a file into shared storage (Download/ZSim, or Pictures/ZSim for an image, where
 * the Gallery shows it); SHARE hands it to Android's share menu through {@link ZsimFileProvider}; PICK opens the system
 * file picker ({@link ZsimPickActivity}) and copies the chosen files into a folder of the app's.
 *
 * <p>Android 10 (API 29, ZSim's minSdk) and later need no storage permission for any of this. Called from C# through JNI
 * (ZSim.Unity.App.AndroidFiles). Every method returns a status line, "ok" or "error", a separator and a detail; none
 * throws into C#. The picker's result comes later through {@link ZsimFilesListener} on the UI thread.
 */
public final class ZsimFiles {
    /** Separates the parts of a status line (unit separator, never in a path). */
    public static final char SEP = '\u001f';

    private static final int BUFFER = 64 * 1024;

    private static ZsimFilesListener pendingPick;

    private ZsimFiles() {
    }

    /** Copies a file into Download/ZSim; "ok", SEP, the path the rider sees (MediaStore may add " (1)" to the name). */
    public static String saveToDownloads(Context context, String sourcePath, String displayName, String mimeType) {
        return insert(context, MediaStore.Downloads.EXTERNAL_CONTENT_URI, Environment.DIRECTORY_DOWNLOADS + "/ZSim",
                sourcePath, displayName, mimeType);
    }

    /** Copies a PNG into Pictures/ZSim, where the Gallery shows it. */
    public static String saveToPictures(Context context, String sourcePath, String displayName) {
        return insert(context, MediaStore.Images.Media.EXTERNAL_CONTENT_URI, Environment.DIRECTORY_PICTURES + "/ZSim",
                sourcePath, displayName, "image/png");
    }

    /** Opens Android's share menu for one of the app's files (under the folders {@link ZsimFileProvider} serves). */
    public static String share(final Activity activity, String sourcePath, String mimeType, final String chooserTitle) {
        try {
            File file = new File(sourcePath);
            if (!file.isFile()) {
                return "error" + SEP + "missing " + sourcePath;
            }

            Uri uri = ZsimFileProvider.uriFor(activity, file);
            if (uri == null) {
                return "error" + SEP + "not in a shared folder: " + sourcePath;
            }

            final Intent send = new Intent(Intent.ACTION_SEND);
            send.setType(mimeType);
            send.putExtra(Intent.EXTRA_STREAM, uri);
            send.setClipData(ClipData.newRawUri(file.getName(), uri));
            send.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            activity.runOnUiThread(new Runnable() {
                @Override
                public void run() {
                    Intent chooser = Intent.createChooser(send, chooserTitle);
                    chooser.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                    activity.startActivity(chooser);
                }
            });
            return "ok" + SEP + uri;
        } catch (Exception e) {
            return "error" + SEP + describe(e);
        }
    }

    /**
     * Opens the system file picker; the chosen files are copied into {@code targetFolder} and the listener gets "ok", then
     * SEP and each copied file's path (a failed one as "!" + name + ": " + reason), or "cancel", or "error" SEP reason.
     */
    public static String pick(final Activity activity, String targetFolder, boolean multiple, ZsimFilesListener listener) {
        pendingPick = listener;
        final Intent intent = new Intent(activity, ZsimPickActivity.class);
        intent.putExtra(ZsimPickActivity.EXTRA_FOLDER, targetFolder);
        intent.putExtra(ZsimPickActivity.EXTRA_MULTIPLE, multiple);
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                try {
                    activity.startActivity(intent);
                } catch (Exception e) {
                    deliver("error" + SEP + describe(e));
                }
            }
        });
        return "ok" + SEP;
    }

    /** The picker's outcome to the waiting listener, once. */
    static void deliver(String line) {
        ZsimFilesListener listener = pendingPick;
        pendingPick = null;
        if (listener != null) {
            listener.onResult(line);
        }
    }

    static void copy(InputStream in, OutputStream out, long maxBytes) throws IOException {
        byte[] buffer = new byte[BUFFER];
        long total = 0;
        int n;
        while ((n = in.read(buffer)) > 0) {
            total += n;
            if (maxBytes > 0 && total > maxBytes) {
                throw new IOException("larger than " + (maxBytes / 1024) + " KB");
            }

            out.write(buffer, 0, n);
        }
    }

    static String describe(Exception e) {
        return e.getClass().getSimpleName() + (e.getMessage() != null ? ": " + e.getMessage() : "");
    }

    private static String insert(Context context, Uri collection, String relativePath, String sourcePath, String displayName, String mimeType) {
        File source = new File(sourcePath);
        if (!source.isFile()) {
            return "error" + SEP + "missing " + sourcePath;
        }

        ContentResolver resolver = context.getContentResolver();
        ContentValues values = new ContentValues();
        values.put(MediaStore.MediaColumns.DISPLAY_NAME, displayName);
        values.put(MediaStore.MediaColumns.MIME_TYPE, mimeType);
        values.put(MediaStore.MediaColumns.RELATIVE_PATH, relativePath);
        values.put(MediaStore.MediaColumns.IS_PENDING, 1);
        Uri item = null;
        try {
            item = resolver.insert(collection, values);
            if (item == null) {
                return "error" + SEP + "the media store refused the file";
            }

            InputStream in = new FileInputStream(source);
            try {
                OutputStream out = resolver.openOutputStream(item);
                if (out == null) {
                    throw new IOException("no output stream");
                }

                try {
                    copy(in, out, 0);
                } finally {
                    out.close();
                }
            } finally {
                in.close();
            }

            ContentValues done = new ContentValues();
            done.put(MediaStore.MediaColumns.IS_PENDING, 0);
            resolver.update(item, done, null, null);
            return "ok" + SEP + relativePath + "/" + nameOf(resolver, item, displayName);
        } catch (Exception e) {
            if (item != null) {
                try {
                    resolver.delete(item, null, null);
                } catch (Exception ignored) {
                    // Nothing more to undo.
                }
            }

            return "error" + SEP + describe(e);
        }
    }

    private static String nameOf(ContentResolver resolver, Uri item, String fallback) {
        Cursor cursor = null;
        try {
            cursor = resolver.query(item, new String[] { MediaStore.MediaColumns.DISPLAY_NAME }, null, null, null);
            if (cursor != null && cursor.moveToFirst()) {
                String name = cursor.getString(0);
                return name != null ? name : fallback;
            }
        } catch (Exception ignored) {
            // The name as asked is close enough.
        } finally {
            if (cursor != null) {
                cursor.close();
            }
        }

        return fallback;
    }
}
