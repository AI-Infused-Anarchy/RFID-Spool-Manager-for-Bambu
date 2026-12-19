import Foundation
@main struct CatalogTest {
    static func main() async throws {
        let delegate: URLSessionTaskDelegate = NoRedirect()
        precondition(delegate.urlSession(_:task:willPerformHTTPRedirection:newRequest:completionHandler:) != nil)
        let index = try await Catalog.download()
        var count=0
        for scan in index.scans {
            let data=try Catalog.record(index.archive,scan.offset)
            let valid=(try? validateSpool(data)) != nil
            precondition(valid == (index.writeIssue(scan) == nil))
            if valid {count += 1}
        }
        print("Validated",index.scans.count,"scans,",count,"structural matches,",index.conflicting.count,"conflicting UIDs")
        precondition(index.scans.count==9572 && count==9528 && index.conflicting.count==1)
        precondition(index.scans.contains { $0.material=="PLA Basic" && $0.rgb=="00AE42" })
    }
}
