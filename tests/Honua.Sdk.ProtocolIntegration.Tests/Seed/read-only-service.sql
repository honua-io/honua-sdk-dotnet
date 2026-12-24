-- A service that allows queries only, with one layer whose rows no test changes.
INSERT INTO honua.services (service_name, description, srid, capabilities)
VALUES ('read_only_service', 'Service that allows queries only', 4326, ARRAY['Query'])
ON CONFLICT (service_name) DO NOTHING;

INSERT INTO honua.layers (layer_id, layer_name, description, table_schema, table_name, geometry_type, srid, extent, metadata)
VALUES (2, 'Read Only Layer', 'Layer that allows queries only', 'honua', 'features', 'Point', 4326,
        ST_MakeEnvelope(-122.5, 37.7, -122.35, 37.84, 4326),
        jsonb_build_object('accessPolicy', jsonb_build_object('allowAnonymous', true)))
ON CONFLICT (layer_id) DO NOTHING;

INSERT INTO honua.layer_fields (layer_id, field_name, field_type, field_order, max_length, nullable, description)
VALUES (2, 'objectid', 'Integer', 0, NULL, false, 'Object ID'),
       (2, 'name', 'String', 1, 255, true, 'Name'),
       (2, 'count', 'Integer', 2, NULL, true, 'Count'),
       (2, 'ratio', 'Double', 3, NULL, true, 'Ratio'),
       (2, 'active', 'Boolean', 4, NULL, true, 'Active flag'),
       (2, 'shape', 'Geometry', 5, NULL, true, 'Geometry')
ON CONFLICT (layer_id, field_name) DO NOTHING;

INSERT INTO honua.service_layers (service_name, layer_id, layer_order)
VALUES ('read_only_service', 2, 0)
ON CONFLICT (service_name, layer_id) DO NOTHING;

INSERT INTO honua.features (layer_id, geometry, attributes)
SELECT 2, ST_SetSRID(ST_MakePoint(longitude, latitude), 4326),
       jsonb_build_object('name', name, 'count', count, 'ratio', ratio, 'active', active)
FROM (VALUES ('Kīlauea', 1, 1.25, true, -122.44, 37.75),
             (NULL, 2, -2.5, false, -122.43, 37.76),
             ('O''Farrell "north"', NULL, 0.1, NULL, -122.42, 37.77)) AS rows(name, count, ratio, active, longitude, latitude)
WHERE NOT EXISTS (SELECT 1 FROM honua.features WHERE layer_id = 2);

SELECT honua.seed_metadata_v2_compat_snapshot();
