/**
 * Shared offline map component (MapLibre GL JS + a local PMTiles file).
 *
 *   const map = new MediRouteMap('map', { selectable: true });
 *   await map.init();
 *   map.onSelect = node => { ... };                     // after a click is snapped to a graph node
 *   map.setRoute('ambulance', lonLatPoints, '#d93025'); // [[lon, lat], ...]
 *   map.setMarker('key', lat, lon, 'text', 'pin-h', 'title');
 *
 * No internet needed at runtime: libraries, fonts, icons and tiles are all served from wwwroot.
 * If wwwroot/map/area.pmtiles does not exist yet, a plain background is used and the road graph is shown instead.
 *
 * MAP-05: blocked roads (red, dashed) and congested roads (orange) are drawn on every map; reloadEdgeState() refreshes them.
 * MAP-06: map.trackVehicles('/api/vehicles') polls the server (which owns the simulation clock, A-9) and animates each vehicle
 *         along the remaining route it is given, at speed x the global 1x/5x/10x factor, re-syncing on every poll.
 * MAP-07: everything outside the covered area is hidden behind a plain background with a dashed outline, and panning is limited to it.
 */
class MediRouteMap {
    constructor(containerId, options = {}) {
        this.containerId = containerId;
        this.options = Object.assign({ selectable: false, showPois: true }, options);
        this.markers = new Map();
        this.onSelect = null;
        this.selected = null;
        this.hasTiles = false;
    }

    static _registerProtocol() {
        if (MediRouteMap._protocol) return;
        MediRouteMap._protocol = new pmtiles.Protocol();
        maplibregl.addProtocol('pmtiles', MediRouteMap._protocol.tile);
    }

    async init() {
        MediRouteMap._registerProtocol();
        const info = await (await fetch('/api/map/info')).json();
        this.info = info;

        let head = { ok: false };
        try { head = await fetch('/map/area.pmtiles', { method: 'HEAD' }); } catch (e) { /* offline fallback */ }
        this.hasTiles = head.ok;

        let style;
        if (this.hasTiles) {
            const text = await (await fetch('/map/style.json')).text();
            style = JSON.parse(text.replaceAll('ORIGIN', location.origin));
        } else {
            style = { version: 8, sources: {}, layers: [{ id: 'background', type: 'background', paint: { 'background-color': '#e9edf1' } }] };
        }

        const spanLat = Math.max(info.maxLat - info.minLat, 0.002);
        const spanLon = Math.max(info.maxLon - info.minLon, 0.002);
        const margin = Math.max(Math.min(spanLat, spanLon) * 0.06, 0.0015);   // a little room around the area, never the whole region
        this.map = new maplibregl.Map({
            container: this.containerId,
            style,
            bounds: [[info.minLon, info.minLat], [info.maxLon, info.maxLat]],
            fitBoundsOptions: { padding: 30 },
            maxBounds: [[info.minLon - margin, info.minLat - margin], [info.maxLon + margin, info.maxLat + margin]],
            attributionControl: { compact: true }
        });
        this.map.addControl(new maplibregl.NavigationControl({ showCompass: false }), 'top-right');
        await new Promise(resolve => this.map.once('load', resolve));

        this._addServiceArea(info);

        this.map.addSource('roads', { type: 'geojson', data: { type: 'FeatureCollection', features: [] } });
        this.map.addLayer({
            id: 'roads-line', type: 'line', source: 'roads',
            layout: { visibility: 'none' },
            paint: {
                'line-color': ['match', ['get', 'status'], 'Blocked', '#d93025', 'Congested', '#f29900', '#5b7083'],
                'line-width': 1.4, 'line-opacity': 0.8
            }
        });
        this._roadsLoaded = false;

        this.map.addSource('edge-state', { type: 'geojson', data: { type: 'FeatureCollection', features: [] } });
        this.map.addLayer({ id: 'edge-state-casing', type: 'line', source: 'edge-state',
            layout: { 'line-cap': 'round' }, paint: { 'line-color': '#ffffff', 'line-width': 9 } });
        this.map.addLayer({ id: 'edge-state-blocked', type: 'line', source: 'edge-state',
            filter: ['==', ['get', 'status'], 'Blocked'], layout: { 'line-cap': 'butt' },
            paint: { 'line-color': '#d93025', 'line-width': 5, 'line-dasharray': [1.2, 1.2] } });
        this.map.addLayer({ id: 'edge-state-congested', type: 'line', source: 'edge-state',
            filter: ['==', ['get', 'status'], 'Congested'], layout: { 'line-cap': 'round' },
            paint: { 'line-color': '#f29900', 'line-width': 5 } });
        await this.reloadEdgeState();

        const toggle = document.getElementById('toggleRoads');
        if (toggle) {
            toggle.checked = !this.hasTiles;
            toggle.addEventListener('change', () => this.showRoads(toggle.checked));
        }
        if (!this.hasTiles) {
            await this.showRoads(true);
            const notice = document.getElementById('mapNotice');
            if (notice) {
                notice.hidden = false;
                notice.textContent = "Offline map tiles are not installed yet, so only the road graph is shown. See the README, 'Offline map tiles'.";
            }
        }

        if (this.options.showPois) this._addPois();
        if (this.options.selectable) this.map.on('click', e => this._onClick(e));
        return this;
    }

    /** MAP-07: a plain mask over everything outside the covered area, with a dashed outline on its edge. */
    _addServiceArea(info) {
        const w = info.minLon, e = info.maxLon, s = info.minLat, n = info.maxLat;
        const outer = [[-180, -85], [180, -85], [180, 85], [-180, 85], [-180, -85]];
        const hole = [[w, s], [w, n], [e, n], [e, s], [w, s]];
        this.map.addSource('area-mask', { type: 'geojson', data: { type: 'Feature', properties: {},
            geometry: { type: 'Polygon', coordinates: [outer, hole] } } });
        this.map.addLayer({ id: 'area-mask-fill', type: 'fill', source: 'area-mask', paint: { 'fill-color': '#e9edf1', 'fill-opacity': 1 } });
        this.map.addSource('area-outline', { type: 'geojson', data: { type: 'Feature', properties: {},
            geometry: { type: 'LineString', coordinates: hole } } });
        this.map.addLayer({ id: 'area-outline-line', type: 'line', source: 'area-outline',
            paint: { 'line-color': '#5b7083', 'line-width': 2, 'line-dasharray': [3, 2] } });
    }

    /** MAP-05: redraw blocked and congested roads from the server. */
    async reloadEdgeState() {
        try {
            const res = await fetch('/api/map/blocked');
            if (!res.ok) return;
            this.map.getSource('edge-state').setData(await res.json());
        } catch (e) { /* offline hiccup: keep what is drawn */ }
    }

    /** MAP-09: cluster nearby points of interest at low zoom; expand a cluster on click. */
    _addPois() {
        const labels = { Hospital: 'H', Pharmacy: 'Rx', Warehouse: 'W', AmbulanceStation: 'A' };
        const features = this.info.pois
            .filter(p => Object.prototype.hasOwnProperty.call(labels, p.type))
            .map(p => ({
                type: 'Feature',
                properties: { id: p.id, name: p.name || p.type, poiType: p.type, label: labels[p.type] },
                geometry: { type: 'Point', coordinates: [p.lon, p.lat] }
            }));

        this.map.addSource('poi-points', {
            type: 'geojson', data: { type: 'FeatureCollection', features },
            cluster: true, clusterRadius: 48, clusterMaxZoom: 13
        });
        this.map.addLayer({
            id: 'poi-clusters', type: 'circle', source: 'poi-points', filter: ['has', 'point_count'],
            paint: {
                'circle-color': '#155e9a',
                'circle-radius': ['step', ['get', 'point_count'], 17, 10, 20, 30, 24],
                'circle-stroke-color': '#ffffff', 'circle-stroke-width': 2
            }
        });
        this.map.addLayer({
            id: 'poi-cluster-count', type: 'symbol', source: 'poi-points', filter: ['has', 'point_count'],
            layout: { 'text-field': ['get', 'point_count_abbreviated'], 'text-size': 12 },
            paint: { 'text-color': '#ffffff' }
        });
        this.map.addLayer({
            id: 'poi-single', type: 'circle', source: 'poi-points', filter: ['!', ['has', 'point_count']],
            paint: {
                'circle-radius': 9,
                'circle-color': ['match', ['get', 'poiType'], 'Hospital', '#b91c1c', 'Pharmacy', '#1d4ed8', 'Warehouse', '#6b21a8', 'AmbulanceStation', '#047857', '#475569'],
                'circle-stroke-color': '#ffffff', 'circle-stroke-width': 2
            }
        });
        this.map.addLayer({
            id: 'poi-single-label', type: 'symbol', source: 'poi-points', filter: ['!', ['has', 'point_count']],
            layout: { 'text-field': ['get', 'label'], 'text-size': 10, 'text-font': ['Noto Sans Medium'] },
            paint: { 'text-color': '#ffffff' }
        });

        this.map.on('click', 'poi-clusters', e => {
            const feature = this.map.queryRenderedFeatures(e.point, { layers: ['poi-clusters'] })[0];
            if (!feature) return;
            const clusterId = feature.properties.cluster_id;
            this.map.getSource('poi-points').getClusterExpansionZoom(clusterId, (err, zoom) => {
                if (!err) this.map.easeTo({ center: feature.geometry.coordinates, zoom });
            });
        });
        this.map.on('click', 'poi-single', e => {
            const feature = e.features && e.features[0];
            if (!feature) return;
            const p = feature.properties;
            new maplibregl.Popup({ closeButton: true, offset: 12 })
                .setLngLat(feature.geometry.coordinates)
                .setText(`${p.name} (${p.poiType})`)
                .addTo(this.map);
        });
        for (const layer of ['poi-clusters', 'poi-single']) {
            this.map.on('mouseenter', layer, () => { this.map.getCanvas().style.cursor = 'pointer'; });
            this.map.on('mouseleave', layer, () => { this.map.getCanvas().style.cursor = ''; });
        }
    }

    async showRoads(on) {
        if (on && !this._roadsLoaded) {
            const data = await (await fetch('/api/map/roads')).json();
            this.map.getSource('roads').setData(data);
            this._roadsLoaded = true;
        }
        this.map.setLayoutProperty('roads-line', 'visibility', on ? 'visible' : 'none');
    }

    async reloadRoads() {
        const data = await (await fetch('/api/map/roads')).json();
        this.map.getSource('roads').setData(data);
        this._roadsLoaded = true;
        await this.reloadEdgeState();
    }

    /** MAP-05 (admin): make roads clickable. callback(properties, lngLat) gets {id, name, status} of the nearest road under the click. */
    enableRoadPicking(callback) {
        this.map.addLayer({ id: 'roads-hit', type: 'line', source: 'roads',
            paint: { 'line-color': '#000000', 'line-width': 18, 'line-opacity': 0.01 } });
        this.map.on('click', e => {
            const r = 9;
            const box = [[e.point.x - r, e.point.y - r], [e.point.x + r, e.point.y + r]];
            const hits = this.map.queryRenderedFeatures(box, { layers: ['roads-hit'] });
            if (hits.length) callback(hits[0].properties, e.lngLat);
        });
        this.map.on('mousemove', e => {
            const r = 6;
            const box = [[e.point.x - r, e.point.y - r], [e.point.x + r, e.point.y + r]];
            this.map.getCanvas().style.cursor = this.map.queryRenderedFeatures(box, { layers: ['roads-hit'] }).length ? 'pointer' : '';
        });
    }

    notify(text) {
        const notice = document.getElementById('mapNotice');
        if (!notice) return;
        notice.hidden = !text;
        notice.textContent = text || '';
    }

    async _onClick(e) {
        let res;
        try { res = await fetch('/api/map/snap?lat=' + e.lngLat.lat + '&lon=' + e.lngLat.lng); }
        catch (err) { this.notify('Could not reach the server. Check the connection and tap again.'); return; }
        if (!res.ok) {   // MAP-04: a tap too far from any road is rejected with a clear message
            let message = 'That point cannot be used. Tap on or near a road.';
            try { message = (await res.json()).error || message; } catch (err) { /* keep the default */ }
            this.notify(message);
            return;
        }
        this.notify('');
        const node = await res.json();
        this.selected = node;
        this.setMarker('selected', node.lat, node.lon, '', 'pin-sel', 'Selected location');
        if (this.onSelect) this.onSelect(node);
    }

    setMarker(key, lat, lon, text, cls, title) {
        this.removeMarker(key);
        const el = document.createElement('div');
        el.className = 'pin ' + cls;
        el.textContent = text;
        if (title) el.title = title;
        this.markers.set(key, new maplibregl.Marker({ element: el }).setLngLat([lon, lat]).addTo(this.map));
    }

    removeMarker(key) {
        const m = this.markers.get(key);
        if (m) { m.remove(); this.markers.delete(key); }
    }

    clearMarkers(prefix) {
        for (const key of [...this.markers.keys()]) if (key.startsWith(prefix)) this.removeMarker(key);
    }

    setRoute(name, coords, color = '#1a73e8') {
        const id = 'route-' + name;
        const data = (coords && coords.length > 1)
            ? { type: 'Feature', properties: {}, geometry: { type: 'LineString', coordinates: coords } }
            : { type: 'FeatureCollection', features: [] };
        if (!this.map.getSource(id)) {
            this.map.addSource(id, { type: 'geojson', data });
            this.map.addLayer({ id: id + '-casing', type: 'line', source: id,
                layout: { 'line-cap': 'round', 'line-join': 'round' },
                paint: { 'line-color': '#ffffff', 'line-width': 9 } });
            this.map.addLayer({ id, type: 'line', source: id,
                layout: { 'line-cap': 'round', 'line-join': 'round' },
                paint: { 'line-color': color, 'line-width': 5 } });
        } else {
            this.map.getSource(id).setData(data);
            this.map.setPaintProperty(id, 'line-color', color);
        }
    }

    clearRoute(name) { this.setRoute(name, null); }

    fitTo(coords, padding = 70) {
        if (!coords || coords.length === 0) return;
        const b = new maplibregl.LngLatBounds(coords[0], coords[0]);
        for (const c of coords) b.extend(c);
        this.map.fitBounds(b, { padding, maxZoom: 17, duration: 600 });
    }

    // ------------------------------------------------------------------ MAP-06: vehicle tracking

    static _meters(a, b) {
        const cos = Math.cos(((a[1] + b[1]) / 2) * Math.PI / 180);
        const dx = (b[0] - a[0]) * cos, dy = b[1] - a[1];
        return Math.sqrt(dx * dx + dy * dy) * 111320;
    }

    /**
     * Polls `url` every `intervalMs` for {simulationSpeed, vehicles:[{type,id,name,lat,lon,finished,speedMetersPerSecond,etaSeconds,route}]}
     * and animates each vehicle along its remaining route. The server clock is the truth: every poll re-syncs the position.
     * options: { intervalMs, onFeed(json), extract(json) -> feed, colors:{Ambulance, Rider}, drawRoutes }
     */
    trackVehicles(url, options = {}) {
        const opt = Object.assign({ intervalMs: 3000, drawRoutes: true, colors: { Ambulance: '#d93025', Rider: '#1a73e8' } }, options);
        this._vehicles = new Map();
        this._simSpeed = 1;
        let lastFrame = performance.now();

        const poll = async () => {
            if (document.hidden) return;
            try {
                const res = await fetch(url, { headers: { 'Accept': 'application/json' } });
                if (!res.ok) return;
                const json = await res.json();
                const feed = opt.extract ? opt.extract(json) : json;
                this._simSpeed = feed.simulationSpeed || 1;
                this._applyFeed(feed, opt);
                if (opt.onFeed) opt.onFeed(json);
            } catch (e) { /* keep animating from the last position */ }
        };

        const frame = now => {
            const dt = Math.min((now - lastFrame) / 1000, 1);
            lastFrame = now;
            for (const v of this._vehicles.values()) this._advance(v, dt);
            this._frameHandle = requestAnimationFrame(frame);
        };

        poll();
        this._pollHandle = setInterval(poll, opt.intervalMs);
        this._frameHandle = requestAnimationFrame(frame);
        return this;
    }

    stopTracking() {
        clearInterval(this._pollHandle);
        cancelAnimationFrame(this._frameHandle);
        if (this._vehicles) for (const key of [...this._vehicles.keys()]) this._dropVehicle(key);
    }

    _applyFeed(feed, opt) {
        const seen = new Set();
        for (const v of feed.vehicles) {
            const key = v.type + '-' + v.id;
            seen.add(key);
            const route = (v.route && v.route.length) ? v.route : [[v.lon, v.lat]];
            const cumulative = [0];
            for (let i = 1; i < route.length; i++) cumulative.push(cumulative[i - 1] + MediRouteMap._meters(route[i - 1], route[i]));
            const state = {
                key, type: v.type, name: v.name, route, cumulative, travelled: 0,
                speed: (v.speedMetersPerSecond || 8), finished: !!v.finished
            };
            this._vehicles.set(key, state);
            const cls = v.type === 'Ambulance' ? 'pin-vehicle pin-vehicle-amb' : 'pin-vehicle pin-vehicle-rider';
            if (!this.markers.has('veh-' + key)) this.setMarker('veh-' + key, v.lat, v.lon, v.type === 'Ambulance' ? 'AMB' : 'R', cls, v.name + (v.finished ? ' (arrived)' : ''));
            else this.markers.get('veh-' + key).setLngLat([v.lon, v.lat]);
            if (opt.drawRoutes) this.setRoute('veh-' + key, route.length > 1 ? route : null, (opt.colors || {})[v.type] || '#1a73e8');
        }
        for (const key of [...this._vehicles.keys()]) if (!seen.has(key)) this._dropVehicle(key);
    }

    _dropVehicle(key) {
        this._vehicles.delete(key);
        this.removeMarker('veh-' + key);
        if (this.map.getSource('route-veh-' + key)) this.clearRoute('veh-' + key);
    }

    _advance(v, dt) {
        if (v.finished || v.route.length < 2) return;
        const total = v.cumulative[v.cumulative.length - 1];
        v.travelled = Math.min(total, v.travelled + v.speed * this._simSpeed * dt);
        let i = 1;
        while (i < v.cumulative.length - 1 && v.cumulative[i] < v.travelled) i++;
        const seg = v.cumulative[i] - v.cumulative[i - 1];
        const t = seg > 0 ? (v.travelled - v.cumulative[i - 1]) / seg : 0;
        const a = v.route[i - 1], b = v.route[i];
        const marker = this.markers.get('veh-' + v.key);
        if (marker) marker.setLngLat([a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t]);
    }
}
