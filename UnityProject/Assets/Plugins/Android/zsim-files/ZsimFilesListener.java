package eu.zycle.zsim.files;

/** The file picker's outcome, implemented in C# (ZSim.Unity.App.AndroidFiles); called once, on the UI thread. */
public interface ZsimFilesListener {
    void onResult(String line);
}
