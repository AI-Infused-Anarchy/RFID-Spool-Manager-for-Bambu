import Foundation
@main struct CatalogTest {
    static func main() throws {
        let index = try Catalog(bounded(URL(fileURLWithPath:CommandLine.arguments[1]),53095954))
        var count=0
        for scan in index.scans {
            let data=try Catalog.record(index.archive,scan.offset)
            if (try? validateSpool(data)) != nil {count += 1}
        }
        print("Validated",index.scans.count,"scans,",count,"structural matches,",index.conflicting.count,"conflicting UIDs")
        precondition(index.scans.count==9572 && count==9528 && index.conflicting.count==1)
        precondition(index.scans.contains { $0.material=="PLA Basic" && $0.rgb=="00AE42" })
    }
}
