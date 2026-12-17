package eu.zycle.zsim.files;

import android.app.Activity;
import android.content.ClipData;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.provider.OpenableColumns;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.ArrayList;
import java.util.List;

/**
 * A see-through activity that opens Android's own file picker (ACTION_OPEN_DOCUMENT: Downloads, Drive, recent files, no
 * file-manager app needed) and copies what the rider chose into a folder of the app's. The result of a picker comes back to an
 * activity, which the Unity activity cannot take from a
 * plugin, hence this one. Files over 4 MB are refused (a .zwo is a few KB).
 */
public final class ZsimPickActivity extends Activity {
    static final String EXTRA_FOLDER = "eu.zycle.zsim.files.FOLDER";
    static final String EXTRA_MULTIPLE = "eu.zycle.zsim.files.MULTIPLE";

    private static final int REQUEST_PICK = 4711;
    private static final long MAX_BYTES = 4L * 1024L * 1024L;

    private boolean delivered;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        if (state != null) {
            // Re-created after a configuration change: the picker is already up.
            return;
        }

        Intent pick = new Intent(Intent.ACTION_OPEN_DOCUMENT);
        pick.addCategory(Intent.CATEGORY_OPENABLE);
        pick.setType("*/*");
        pick.putExtra(Intent.EXTRA_ALLOW_MULTIPLE, getIntent().getBooleanExtra(EXTRA_MULTIPLE, false));
        try {
            startActivityForResult(pick, REQUEST_PICK);
        } catch (Exception e) {
            finishWith("error" + ZsimFiles.SEP + ZsimFiles.describe(e));
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != REQUEST_PICK) {
            return;
        }

        if (resultCode != RESULT_OK || data == null) {
            finishWith("cancel");
            return;
        }

        List<Uri> uris = new ArrayList<Uri>();
        ClipData clip = data.getClipData();
        if (clip != null) {
            for (int i = 0; i < clip.getItemCount(); i++) {
                uris.add(clip.getItemAt(i).getUri());
            }
        } else if (data.getData() != null) {
            uris.add(data.getData());
        }

        String folderPath = getIntent().getStringExtra(EXTRA_FOLDER);
        File folder = new File(folderPath != null ? folderPath : getCacheDir().getAbsolutePath());
        folder.mkdirs();
        StringBuilder line = new StringBuilder("ok");
        for (Uri uri : uris) {
            String name = safeName(displayName(uri));
            try {
                File target = unique(folder, name);
                InputStream in = getContentResolver().openInputStream(uri);
                if (in == null) {
                    throw new java.io.IOException("cannot open");
                }

                try {
                    OutputStream out = new FileOutputStream(target);
                    try {
                        ZsimFiles.copy(in, out, MAX_BYTES);
                    } catch (Exception e) {
                        out.close();
                        target.delete();
                        throw e;
                    }

                    out.close();
                } finally {
                    in.close();
                }

                line.append(ZsimFiles.SEP).append(target.getAbsolutePath());
            } catch (Exception e) {
                line.append(ZsimFiles.SEP).append('!').append(name).append(": ").append(ZsimFiles.describe(e));
            }
        }

        finishWith(line.toString());
    }

    @Override
    protected void onDestroy() {
        // Closed without a result (the system took the activity away): the waiting C# side must hear something.
        if (!delivered && isFinishing()) {
            finishWith("cancel");
        }

        super.onDestroy();
    }

    private void finishWith(String line) {
        if (!delivered) {
            delivered = true;
            ZsimFiles.deliver(line);
        }

        if (!isFinishing()) {
            finish();
            overridePendingTransition(0, 0);
        }
    }

    private String displayName(Uri uri) {
        Cursor cursor = null;
        try {
            cursor = getContentResolver().query(uri, new String[] { OpenableColumns.DISPLAY_NAME }, null, null, null);
            if (cursor != null && cursor.moveToFirst() && cursor.getString(0) != null) {
                return cursor.getString(0);
            }
        } catch (Exception ignored) {
            // Fall back to the URI's last part.
        } finally {
            if (cursor != null) {
                cursor.close();
            }
        }

        String last = uri.getLastPathSegment();
        return last != null ? last : "file";
    }

    private static String safeName(String name) {
        int slash = Math.max(name.lastIndexOf('/'), name.lastIndexOf(':'));
        String plain = slash >= 0 ? name.substring(slash + 1) : name;
        plain = plain.replaceAll("[\\\\/:*?\"<>|\\x00-\\x1f]", "_").trim();
        return plain.isEmpty() || plain.equals(".") || plain.equals("..") ? "file" : plain;
    }

    private static File unique(File folder, String name) {
        File target = new File(folder, name);
        int dot = name.lastIndexOf('.');
        String stem = dot > 0 ? name.substring(0, dot) : name;
        String extension = dot > 0 ? name.substring(dot) : "";
        for (int n = 2; target.exists(); n++) {
            target = new File(folder, stem + "-" + n + extension);
        }

        return target;
    }
}
