-- The test service allows replicas, so that offline clients can download its changes.
UPDATE honua.services
SET capabilities = capabilities || ARRAY['Sync'], updated_at = NOW()
WHERE service_name = 'test_service' AND NOT 'Sync' = ANY (capabilities);

SELECT honua.seed_metadata_v2_compat_snapshot();
