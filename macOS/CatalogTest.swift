import Foundation
@main struct CatalogTest {
    static func main() throws {
        let index = try Catalog(bounded(URL(fileURLWithPath:CommandLine.arguments[1]),53095954))
        print("Validated",index.scans.count,"scans")
        precondition(index.scans.contains { $0.material=="PLA Basic" && $0.rgb=="00AE42" })
    }
}
