// Prints macOS ProcessInfo.thermalState once per second: 0 nominal, 1 fair, 2 serious, 3 critical.
// Compiled and started by tools/playtest/machine-log.sh; needs no elevated rights.
import Foundation
setvbuf(stdout, nil, _IOLBF, 0)
while true {
    print(String(format: "%.1f %d", Date().timeIntervalSince1970, ProcessInfo.processInfo.thermalState.rawValue))
    Thread.sleep(forTimeInterval: 1)
}
